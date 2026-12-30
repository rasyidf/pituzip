using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.ViewModels;

// Creating archives and changing the open one.
public sealed partial class MainWindowViewModel
{
    /// <summary>True if the open archive can be changed now.</summary>
    public bool CanEdit => IsIdle && IsEditable;

    /// <summary>Explains the Add button, or why it is off.</summary>
    public string EditTip => !IsArchiveShown ? "Open or create an archive first"
        : IsDecrypted && !HasOuter ? "This archive is encrypted. Extract it first to change it"
        : IsNested ? "Extract this archive from the other one first to change it"
        : IsEditable ? "Add to the current folder" : "This archive can only be read";

    /// <summary>What dropping files on the right half of the window does.</summary>
    public string DropActionText => IsEditable ? $"Add to {CurrentFolder?.Name}" : "Create a new archive";

    private bool IsEditable => IsExplorer && _archive is { CanEdit: true } && !IsNested;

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
        if (await _dialogs.AskCompressAsync(SuggestArchivePath(paths), items, paths is [var only] && File.Exists(only) ? only : null) is not { } request)
        {
            return;
        }

        if (Extensions.Formats.FirstOrDefault(f => f.Id == request.Format) is not { } format)
        {
            await _dialogs.ShowMessageAsync("Unknown format", $"The format {request.Format} is not available.");
            return;
        }

        IArchiveEncryption? outer = null;
        if (request.OuterEncryption is { } id)
        {
            outer = Extensions.Encryptions.FirstOrDefault(e => e.Id == id);
            if (outer is null)
            {
                await _dialogs.ShowMessageAsync("Unknown encryption", $"The encryption {id} is not available.");
                return;
            }

            if (request.VolumeBytes is not null || string.IsNullOrEmpty(request.Password))
            {
                await _dialogs.ShowMessageAsync("Cannot encrypt", request.VolumeBytes is not null
                    ? "An archive with this encryption cannot be split into parts."
                    : "Enter a password to encrypt the archive.");
                return;
            }
        }

        // The file to open afterwards: a split archive has no file with the plain name, and an outer encryption adds to it.
        string target = Path.GetFullPath(request.VolumeBytes is not null ? SplitFile.PartPath(request.Path, 1)
            : outer is null ? request.Path : $"{request.Path}.{outer.Extension}");
        string name = Path.GetFileName(target);
        bool exists = File.Exists(target);
        if (exists && !await _dialogs.ConfirmAsync("Replace archive", $"{name} already exists. Replace it?", "Replace"))
        {
            return;
        }

        if (await ScanAsync(paths, string.Empty, target) is not { } scan)
        {
            return;
        }

        string whole = Path.GetFullPath(request.Path);
        IReadOnlyList<SourceItem> sources = [.. scan.Items.Where(i => !(request.SkipSystemFiles && IsSystemFile(i))
            && !(request.VolumeBytes is not null && SplitFile.IsPartOf(i.DiskPath, whole)))];
        OperationSummary? summary = null;
        Func<Task>? reopen = CloseToReplace(target);
        bool completed = await RunAsync($"Creating {name}…", (progress, token) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(whole)!);
            var job = new OutputJob(_library.Value, whole, sources, request, exists, progress, token);
            summary = outer is null ? Guard(format.Name, () => format.Create(job)) : CreateEncrypted(format, outer, job, target);
        });
        if (!completed || _disposed)
        {
            if (reopen is not null && !_disposed)
            {
                string status = Status;
                await reopen();
                Status = status;
            }

            return;
        }

        if (format.CanOpen)
        {
            await OpenPathAsync(target, request.Password, string.Empty);
        }
        else
        {
            await Start.RefreshAsync();
        }

        await ShowResultAsync("Compressed", summary!.SucceededCount, [.. scan.Issues, .. summary.Issues], $" into {name}");
        if (request.TestAfterCreate && format.CanOpen && OutermostPath == target)
        {
            await TestAsync();
        }
    }

    /// <summary>
    /// Closes the open archive if a new one will take its place, as Windows does not replace a file that is in use.
    /// </summary>
    /// <param name="target">Full path of the new archive, or of its first part.</param>
    /// <returns>Opens the old archive again, for when it was not replaced. Null if it was not closed.</returns>
    private Func<Task>? CloseToReplace(string target)
    {
        if (!string.Equals(OutermostPath, target, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // The folder and the password belong to the shown archive, which may be inside the one on disk.
        string path = OutermostPath!;
        string? password = IsNested ? null : _archive!.Password;
        string folder = IsNested ? string.Empty : CurrentFolder!.FullPath;
        CloseArchive();
        return () => OpenPathAsync(path, password, folder);
    }

    /// <summary>
    /// Writes the archive into a hidden folder beside the target and encrypts it from there. The plain archive never stays.
    /// </summary>
    private static OperationSummary CreateEncrypted(IOutputFormat format, IArchiveEncryption encryption, OutputJob job, string target)
    {
        // A folder, so the archive keeps its name: formats such as tar.gz name what is inside after it.
        string folder = Path.Combine(Path.GetDirectoryName(target)!, $".{Guid.NewGuid():N}.7zpart");
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            // Others who can read the target's folder must not see the plain archive in the meantime.
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        try
        {
            string plain = Path.Combine(folder, Path.GetFileName(job.Path));
            OutputJob inside = job with { Path = plain, Settings = job.Settings with { Password = null }, Overwrite = false };
            OperationSummary summary = Guard(format.Name, () => format.Create(inside));
            Guard(encryption.Name, () =>
            {
                EncryptedFile.Encrypt(encryption, plain, target, job.Settings.Password!, job.Overwrite,
                    job.Progress is null ? null : new EncryptingProgress(job.Progress), job.CancellationToken);
                return true;
            });
            return summary;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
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
        PasswordFinder finder = FindPasswordFor(name);
        while (summary is null)
        {
            if (wrongPassword is { } wasWrong)
            {
                if (await finder.NextAsync(wasWrong) is not { } password)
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

        if (summary is not null)
        {
            await finder.AcceptAsync();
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

    /// <summary>Says in the status that the second pass of the bar is the encryption.</summary>
    private sealed class EncryptingProgress(IProgress<OperationProgress> progress) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => progress.Report(value with { CurrentPath = "(encrypting)", CurrentCompleted = value.Completed, CurrentTotal = value.Total });
    }
}