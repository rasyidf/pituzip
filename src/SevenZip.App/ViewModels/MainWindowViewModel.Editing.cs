using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.ViewModels;

// Creating archives and changing the open one.
public sealed partial class MainWindowViewModel
{
    /// <summary>True if the open archive can be changed now.</summary>
    public bool CanEdit => IsIdle && IsEditable;

    /// <summary>Explains the Add button, or why it is off.</summary>
    public string EditTip => !HasArchive ? "Open or create an archive first"
        : IsNested ? "Extract this archive from the other one first to change it"
        : IsEditable ? "Add to the current folder" : "This archive can only be read";

    /// <summary>What dropping files on the right half of the window does.</summary>
    public string DropActionText => IsEditable ? $"Add to {CurrentFolder?.Name}" : "Create a new archive";

    private bool IsEditable => _archive is { CanEdit: true } && !IsNested;

    private bool CanRename => CanEdit && SelectedItems.Count == 1;

    private bool CanDelete => CanEdit && SelectedItems.Count > 0;

    /// <summary>Adds files to the open archive or, if that is not possible, puts them in a new one.</summary>
    public Task AddOrCompressAsync(IReadOnlyList<string> paths) => CanEdit ? AddAsync(paths) : CompressAsync(paths);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task NewFromFilesAsync() => await CompressAsync(await _dialogs.PickFilesAsync());

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task NewFromFoldersAsync() => await CompressAsync(await _dialogs.PickFoldersAsync());

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task AddFilesAsync() => await AddAsync(await _dialogs.PickFilesAsync());

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task AddFoldersAsync() => await AddAsync(await _dialogs.PickFoldersAsync());

    [RelayCommand(CanExecute = nameof(CanRename))]
    private async Task RenameAsync()
    {
        ArchiveNode node = SelectedItems[0];
        if (await _dialogs.AskNameAsync(node.Name) is not { } name || name == node.Name)
        {
            return;
        }

        if (node.Parent!.Children.Any(c => c != node && c.Name == name))
        {
            await _dialogs.ShowMessageAsync("Name already used", $"This folder already has an item called {name}.");
            return;
        }

        string parent = node.Parent.FullPath;
        string oldPath = node.FullPath;
        string newPath = parent.Length == 0 ? name : $"{parent}/{name}";
        var renames = node.SelfAndDescendants()
            .Where(n => n.Entry is not null)
            .ToDictionary(n => n.Entry!, n => newPath + n.FullPath[oldPath.Length..]);
        if (await EditAsync("Renaming in", new ArchiveEdit { Rename = renames }) is not null)
        {
            Status = $"Renamed {node.Name} to {name}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        int count = SelectedItems.Count;
        string what = count == 1 ? SelectedItems[0].Name : $"{count} items";
        ArchiveEntry[] entries = [.. SelectedItems.SelectMany(n => n.CollectEntries())];
        if (await _dialogs.ConfirmAsync("Delete from archive", $"Delete {what} from {Path.GetFileName(_archive!.FilePath)}? This cannot be undone.", "Delete")
            && await EditAsync("Deleting from", new ArchiveEdit { Delete = entries }) is not null)
        {
            Status = $"Deleted {what}";
        }
    }

    private async Task AddAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || !CanEdit)
        {
            return;
        }

        ArchiveNode folder = CurrentFolder!;
        string archivePath = _archive!.FilePath;
        if (await ScanAsync(paths, folder.FullPath, archivePath) is not { } scan)
        {
            return;
        }

        var existing = folder.PathFromRoot()[0].SelfAndDescendants().Where(n => !n.IsDirectory).Select(n => n.FullPath).ToHashSet(StringComparer.Ordinal);
        int replaced = scan.Items.Count(i => !i.IsDirectory && existing.Contains(i.ArchivePath));
        if (replaced > 0 && !await _dialogs.ConfirmAsync("Replace files",
            $"{Count(replaced, "file")} in the archive will be replaced. This cannot be undone.", "Replace"))
        {
            ShowFolderStatus();
            return;
        }

        if (await EditAsync("Adding to", new ArchiveEdit { Add = scan.Items }) is { } summary)
        {
            await ShowResultAsync("Added", summary.SucceededCount, [.. scan.Issues, .. summary.Issues], string.Empty);
        }
    }

    private async Task CompressAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || IsBusy || _disposed)
        {
            return;
        }

        string items = paths.Count == 1 ? Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0])) : $"{paths.Count} items";
        if (await _dialogs.AskCompressAsync(SuggestArchivePath(paths), items) is not { } request)
        {
            return;
        }

        string name = Path.GetFileName(request.Path);
        bool exists = File.Exists(request.Path);
        if (exists && !await _dialogs.ConfirmAsync("Replace archive", $"{name} already exists. Replace it?", "Replace"))
        {
            return;
        }

        if (await ScanAsync(paths, string.Empty, request.Path) is not { } scan)
        {
            return;
        }

        IReadOnlyList<SourceItem> sources = request.SkipSystemFiles ? [.. scan.Items.Where(i => !IsSystemFile(i))] : scan.Items;
        OperationSummary? summary = null;
        bool completed = await RunAsync($"Creating {name}…", (progress, token) =>
        {
            SevenZipLibrary engine = _library.Value;
            var options = new CreateOptions(engine.Formats.Single(f => f.Name == request.Format))
            {
                Strength = request.Strength,
                Password = request.Password,
                EncryptNames = request.EncryptNames,
                Method = request.Method,
                DictionaryMegabytes = request.DictionaryMegabytes,
                Solid = request.Solid,
                Threads = request.Threads,
            };
            Directory.CreateDirectory(Path.GetDirectoryName(request.Path)!);
            summary = engine.Create(request.Path, sources, options, exists, progress, token);
        });
        if (completed && !_disposed)
        {
            await OpenPathAsync(request.Path, request.Password, string.Empty);
            await ShowResultAsync("Compressed", summary!.SucceededCount, [.. scan.Issues, .. summary.Issues], $" into {name}");
            if (request.TestAfterCreate && _archive?.FilePath == Path.GetFullPath(request.Path))
            {
                await TestAsync();
            }
        }
    }

    /// <summary>Lists what to add. Returns null if that failed, was cancelled or found nothing.</summary>
    private async Task<SourceScan?> ScanAsync(IReadOnlyList<string> paths, string folder, string exclude)
    {
        SourceScan? scan = null;
        if (!await RunAsync("Reading files…", (_, token) => scan = SourceScan.Run(paths, folder, exclude, token)) || _disposed)
        {
            return null;
        }

        if (scan!.Items.Count == 0)
        {
            Status = string.Empty;
            await _dialogs.ShowMessageAsync("Nothing to add", "None of the items can be added:", [.. scan.Issues.Select(Describe)]);
            return null;
        }

        return scan;
    }

    /// <summary>Applies changes, asking for the password when needed, and shows the updated archive in the same folder.</summary>
    /// <returns>The outcome, or null if the archive was not changed.</returns>
    private async Task<OperationSummary?> EditAsync(string verb, ArchiveEdit edit)
    {
        SevenZipArchive archive = _archive!;
        string name = Path.GetFileName(archive.FilePath);
        string folder = CurrentFolder!.FullPath;
        bool? wrongPassword = archive is { IsEncrypted: true, Password: null } ? false : null;
        OperationSummary? summary = null;
        while (summary is null)
        {
            if (wrongPassword is { } wasWrong)
            {
                if (await _dialogs.AskPasswordAsync(name, wasWrong) is not { } password)
                {
                    archive.Password = wasWrong ? null : archive.Password;
                    ShowFolderStatus();
                    return null;
                }

                archive.Password = password;
            }

            bool completed = await RunAsync($"{verb} {name}…", (progress, token) =>
            {
                try
                {
                    summary = archive.Update(edit, progress, token);
                }
                catch (ArchivePasswordException e)
                {
                    wrongPassword = e.WasProvided;
                }
            });
            if (!completed)
            {
                break;
            }
        }

        // Also reopen if replacing the file failed at the very last step: the old archive is closed by then.
        if (archive.IsClosed && !_disposed)
        {
            string status = Status;
            await OpenPathAsync(archive.FilePath, archive.Password, folder);
            if (_archive == archive)
            {
                CloseArchive();
            }
            else if (summary is null)
            {
                Status = status;
            }
        }

        return _disposed ? null : summary;
    }

    private void CloseArchive()
    {
        CloseCurrent();
        SelectedItems = [];
        SearchText = string.Empty;
        CurrentFolder = null;
        Title = AppName;
    }

    /// <summary>True for files that macOS and Windows add to folders for their own use.</summary>
    private static bool IsSystemFile(SourceItem item) =>
        !item.IsDirectory && Path.GetFileName(item.DiskPath) is { } name
        && (name is ".DS_Store" or "Thumbs.db" or "desktop.ini" || name.StartsWith("._", StringComparison.Ordinal));

    /// <summary>Suggests an archive beside the items, without an extension.</summary>
    private static string SuggestArchivePath(IReadOnlyList<string> paths)
    {
        string first = Path.TrimEndingDirectorySeparator(Path.GetFullPath(paths[0]));
        string folder = Path.GetDirectoryName(first) ?? first;
        string name = paths.Count > 1 ? Path.GetFileName(folder)
            : Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first);
        return Path.Combine(folder, name.Length == 0 ? "Archive" : name);
    }
}