using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.ViewModels;

// Showing a file without another app, and moving files between the lists, the desktop and other apps.
public sealed partial class MainWindowViewModel
{
    // What was unpacked last to be dragged or copied. The files stay until the app closes, as others may still be reading them.
    private (SevenZipArchive Archive, IReadOnlyList<ArchiveNode> Nodes, IReadOnlyList<string> Paths)? _unpacked;

    /// <summary>True if the selection is one file that can be shown.</summary>
    public bool CanPreview => IsIdle && (IsArchiveShown ? SelectedItems is [{ IsDirectory: false }] : IsDiskShown && Start.HasOneFileSelected);

    /// <summary>True if the selection is one file that another app can open.</summary>
    public bool CanOpenInDefaultApp => CanPreview;

    /// <summary>True if opening the selected item of the archive shows it in the list. Other files are only previewed.</summary>
    public bool CanOpenSelected => SelectedItems is [var node] && (node.IsDirectory || LooksLikeArchive(node));

    /// <summary>True if there is a selection to copy.</summary>
    public bool CanCopy => IsIdle && (IsArchiveShown ? HasItemsSelected : IsDiskShown && Start.HasSelection);

    /// <summary>True if files can be pasted: into an archive that can be changed, or a folder on disk.</summary>
    public bool CanPaste => CanEdit || (IsIdle && IsDiskShown);

    /// <summary>Shows the selected file in a window of this app.</summary>
    [RelayCommand(CanExecute = nameof(CanPreview))]
    private Task PreviewAsync() => IsArchiveShown ? PreviewAsync(SelectedItems[0]) : PreviewAsync(Start.SelectedItems[0]);

    private async Task PreviewAsync(DiskItem item)
    {
        if (await PreviewAsync(item.Path, Status))
        {
            await _dialogs.OpenFileAsync(item.Path);
        }
    }

    private async Task PreviewAsync(ArchiveNode node)
    {
        string previousStatus = Status;
        if (await UnpackToTemporaryAsync(node.Entry!) is not { } path)
        {
            return;
        }

        bool openInApp;
        try
        {
            openInApp = await PreviewAsync(path, previousStatus);
        }
        finally
        {
            TemporaryFolder.DeleteQuietly(Path.GetDirectoryName(path)!);
        }

        // Unpacked again, as a program needs the files around it, and the copy has to stay until the app closes.
        if (openInApp && !_disposed)
        {
            await OpenInDefaultAppAsync(node);
        }
    }

    /// <summary>Shows a file. Returns true if the user wants to go on in its usual app.</summary>
    private async Task<bool> PreviewAsync(string path, string previousStatus)
    {
        FilePreview? preview = null;
        if (!await RunAsync($"Reading {Path.GetFileName(path)}…", (_, token) => preview = FilePreview.Load(path, _library, token)) || _disposed)
        {
            return false;
        }

        Status = previousStatus;
        return await _dialogs.ShowPreviewAsync(preview!);
    }

    /// <summary>Puts the selected files and folders on the clipboard, for the file manager and other apps.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyAsync()
    {
        if (await GetSelectedFilesAsync() is { Count: > 0 } paths)
        {
            await _dialogs.CopyFilesAsync(paths);
            Status = $"Copied {Count(paths.Count, "item")}";
        }
    }

    /// <summary>Adds the files on the clipboard to the open archive, or copies them to the shown folder.</summary>
    [RelayCommand(CanExecute = nameof(CanPaste))]
    private async Task PasteAsync()
    {
        IReadOnlyList<string> paths = await _dialogs.GetCopiedFilesAsync();
        if (paths.Count == 0)
        {
            Status = "There are no files on the clipboard";
        }
        else if (IsArchiveShown)
        {
            await AddAsync(paths);
        }
        else
        {
            await CopyToFolderAsync(paths, Start.CurrentPath);
        }
    }

    /// <summary>
    /// The paths of the selected items on disk. Items of an archive are unpacked to a temporary folder first, but only once for
    /// the same selection. Empty if that failed or was cancelled.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetSelectedFilesAsync()
    {
        if (!CanCopy)
        {
            return [];
        }

        if (!IsArchiveShown)
        {
            return [.. Start.SelectedItems.Select(i => i.Path)];
        }

        SevenZipArchive archive = _archive!;
        IReadOnlyList<ArchiveNode> nodes = SelectedItems;
        if (_unpacked is { } last && last.Archive == archive && last.Nodes.SequenceEqual(nodes) && last.Paths.All(Path.Exists))
        {
            return last.Paths;
        }

        string folder;
        try
        {
            folder = CreateTemporaryFolder();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await ReportAsync("Something went wrong", e.Message);
            return [];
        }

        bool finished = await ProcessAsync(archive, SelectedEntries(archive), "Unpacking from", "Unpacked", string.Empty,
            (batch, progress, token) => archive.Extract(folder, batch, OverwriteMode.Overwrite, progress, token));

        // Items with unsafe paths and links were not unpacked. Their paths must not lead to something else either.
        string[] paths = !finished || _disposed ? [] : [.. nodes.Select(n => Path.GetFullPath(n.FullPath, folder))
            .Where(p => p.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) && Path.Exists(p)).Distinct()];
        if (paths.Length == 0)
        {
            TemporaryFolder.DeleteQuietly(folder);
            return [];
        }

        _unpacked = (archive, nodes, paths);
        return paths;
    }

    /// <summary>Says that the unpacked files wait for another drag, as the mouse button was released too early.</summary>
    public void ShowReadyToDrag()
    {
        if (IsIdle)
        {
            Status = "Unpacked. Drag the items again to drop them";
        }
    }

    private async Task CopyToFolderAsync(IReadOnlyList<string> paths, string folder)
    {
        var problems = new List<string>();
        int copied = 0;
        bool completed = await RunAsync($"Copying {Count(paths.Count, "item")}…", (_, token) =>
        {
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    FileCopy.Copy(path, folder, problems, token);
                    copied++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{Path.GetFileName(path)}: {e.Message}");
                }
            }
        });
        string status = Status;
        await Start.RefreshAsync();
        Status = completed ? $"Pasted {Count(copied, "item")}" : status;
        if (completed && problems.Count > 0)
        {
            await _dialogs.ShowMessageAsync("Pasted with problems", $"{Count(problems.Count, "item")} could not be copied:", problems);
        }
    }
}