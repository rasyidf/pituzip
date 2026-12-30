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

    /// <summary>The items of the visible list in the order the user sees, which sorting changes. Set by the window.</summary>
    public Func<System.Collections.IEnumerable?>? ShownOrder { get; set; }

    private async Task PreviewAsync(DiskItem item)
    {
        DiskItem[] files = [.. InShownOrder(Start.Items).Where(i => !i.IsDirectory)];
        if (await PreviewAsync(files, item, i => i.Name, i => LoadPreviewAsync(i.Path)) is var (file, answer))
        {
            await (answer.UseDefaultApp ? _dialogs.OpenFileAsync(file.Path) : _dialogs.OpenFileWithAsync(file.Path, answer.App));
        }
    }

    private async Task PreviewAsync(ArchiveNode node)
    {
        ArchiveNode[] files = [.. InShownOrder(Items).Where(n => !n.IsDirectory)];

        // Unpacked again to open it, as a program needs the files around it, and the copy has to stay until the app closes.
        if (await PreviewAsync(files, node, n => n.Name, LoadPreviewAsync) is var (file, answer) && !_disposed)
        {
            await OpenInAppAsync(file, answer.UseDefaultApp ? _dialogs.OpenFileAsync : path => _dialogs.OpenFileWithAsync(path, answer.App));
        }
    }

    /// <summary>Shows a file, and others the user goes to. Returns the one to open with an app, if the user wants that.</summary>
    private async Task<(T File, PreviewAnswer Answer)?> PreviewAsync<T>(T[] files, T first, Func<T, string> name, Func<T, Task<FilePreview?>> load)
        where T : class
    {
        string previousStatus = Status;
        async Task<FilePreview?> LoadAsync(T file)
        {
            // After a cancelled one, this has to wait until that has ended.
            while (IsBusy && !_disposed)
            {
                await Task.Delay(10);
            }

            FilePreview? preview = _disposed ? null : await load(file);
            Status = preview is null ? Status : previousStatus;
            return preview;
        }

        if (await LoadAsync(first) is not { } preview)
        {
            return null;
        }

        // What the list no longer has, such as after a search, is still shown by itself.
        files = files.Contains(first) ? files : [first];
        var session = new PreviewSession([.. files.Select(name)], Array.IndexOf(files, first), preview, i => LoadAsync(files[i]),
            () => _cancellation?.Cancel());
        PreviewAnswer? answer = await _dialogs.ShowPreviewAsync(session);
        Status = IsBusy ? Status : previousStatus;
        return answer is null ? null : (files[answer.Index], answer);
    }

    private IEnumerable<T> InShownOrder<T>(IReadOnlyList<T> items) =>
        ShownOrder?.Invoke()?.OfType<T>().ToList() is { } shown && shown.Count == items.Count ? shown : items;

    private async Task<FilePreview?> LoadPreviewAsync(ArchiveNode node)
    {
        if (await UnpackToTemporaryAsync(node.Entry!) is not { } path)
        {
            return null;
        }

        try
        {
            return await LoadPreviewAsync(path);
        }
        finally
        {
            TemporaryFolder.DeleteQuietly(Path.GetDirectoryName(path)!);
        }
    }

    private async Task<FilePreview?> LoadPreviewAsync(string path)
    {
        FilePreview? preview = null;
        return await RunAsync(Tr.Get("status.busy.reading", Path.GetFileName(path)), (_, token) => preview = FilePreview.Load(path, _library, token)) && !_disposed
            ? preview : null;
    }

    /// <summary>Puts the selected files and folders on the clipboard, for the file manager and other apps.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyAsync()
    {
        if (await GetSelectedFilesAsync() is { Count: > 0 } paths)
        {
            await _dialogs.CopyFilesAsync(paths);
            Status = Tr.Get("status.done.copied", CountItems(paths.Count));
        }
    }

    /// <summary>Adds the files on the clipboard to the open archive, or copies them to the shown folder.</summary>
    [RelayCommand(CanExecute = nameof(CanPaste))]
    private async Task PasteAsync()
    {
        IReadOnlyList<string> paths = await _dialogs.GetCopiedFilesAsync();
        if (paths.Count == 0)
        {
            Status = Tr.Get("status.clipboardEmpty");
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
            await ReportAsync(Tr.Get("errors.title"), e.Message);
            return [];
        }

        bool finished = await ProcessAsync(archive, SelectedEntries(archive), n => Tr.Get("status.busy.unpacking", n), n => Tr.Get("status.done.unpacked", n),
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
            Status = Tr.Get("status.readyToDrag");
        }
    }

    private async Task CopyToFolderAsync(IReadOnlyList<string> paths, string folder)
    {
        var problems = new List<string>();
        int copied = 0;
        bool completed = await RunAsync(Tr.Get("status.busy.copying", CountItems(paths.Count)), (_, token) =>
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
        Status = completed ? Tr.Get("status.done.pasted", CountItems(copied)) : status;
        if (completed && problems.Count > 0)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("status.finishedWithProblems"), Tr.Get("errors.copy.message", CountItems(problems.Count)), problems);
        }
    }
}