using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

// Creating archives and changing the open one.
public sealed partial class MainWindowViewModel
{
    /// <summary>True if the open archive can be changed now.</summary>
    public bool CanEdit => IsIdle && IsEditable;

    /// <summary>Explains the Add button, or why it is off.</summary>
    public string EditTip => !IsArchiveShown ? Tr.Get("ribbon.tips.addNothingOpen")
        : Link is not null ? NotForLinks
        : IsCopyOrLink && !HasOuter ? Tr.Get("ribbon.tips.addEncrypted")
        : IsNested ? Tr.Get("ribbon.tips.addNested")
        : IsEditable ? Tr.Get("ribbon.tips.add") : Tr.Get("ribbon.tips.addReadOnly");

    /// <summary>What dropping files on the right half of the window does.</summary>
    public string DropActionText => IsEditable ? Tr.Get("pages.explorer.drop.addTo", CurrentFolder?.Name) : Tr.Get("pages.explorer.drop.create");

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
            await _dialogs.ShowMessageAsync(Tr.Get("dialogs.rename.nameUsed.title"), Tr.Get("dialogs.rename.nameUsed.message", name));
            return;
        }

        string parent = node.Parent.FullPath;
        string oldPath = node.FullPath;
        string newPath = parent.Length == 0 ? name : $"{parent}/{name}";
        var renames = node.SelfAndDescendants()
            .Where(n => n.Entry is not null)
            .ToDictionary(n => n.Entry!, n => newPath + n.FullPath[oldPath.Length..]);
        if (await EditAsync(n => Tr.Get("status.busy.renaming", n), new ArchiveEdit { Rename = renames }) is not null)
        {
            Status = Tr.Get("status.done.renamed", node.Name, name);
        }
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        int count = SelectedItems.Count;
        string what = count == 1 ? SelectedItems[0].Name : CountItems(count);
        ArchiveEntry[] entries = [.. SelectedItems.SelectMany(n => n.CollectEntries())];
        if (await _dialogs.ConfirmAsync(Tr.Get("dialogs.delete.title"), Tr.Get("dialogs.delete.message", what, Path.GetFileName(_archive!.FilePath)), Tr.Get("common.actions.delete"), isDestructive: true)
            && await EditAsync(n => Tr.Get("status.busy.deleting", n), new ArchiveEdit { Delete = entries }) is not null)
        {
            Status = Tr.Get("status.done.deleted", what);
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
        if (replaced > 0 && !await _dialogs.ConfirmAsync(Tr.Get("dialogs.replace.files.title"),
            Tr.Get("dialogs.replace.files.message", CountFiles(replaced)), Tr.Get("common.actions.replace")))
        {
            ShowFolderStatus();
            return;
        }

        if (await EditAsync(n => Tr.Get("status.busy.adding", n), new ArchiveEdit { Add = scan.Items }) is { } summary)
        {
            await ShowResultAsync(n => Tr.Get("status.done.added", n), summary.SucceededCount, [.. scan.Issues, .. summary.Issues]);
        }
    }

    /// <summary>Name of the archive that <see cref="CompressQuicklyCommand"/> makes, for its label.</summary>
    public string CompressQuicklyLabel => Start.HasSelection
        // An underscore would mark the next letter as a shortcut key.
        ? Tr.Get("pages.explorer.menu.compressToNamed", Path.GetFileName(QuickTarget([.. Start.SelectedItems.Select(i => i.Path)])).Replace("_", "__")) : string.Empty;

    /// <summary>Says that the remembered choices changed.</summary>
    internal void UpdateQuickLabel() => OnPropertyChanged(nameof(CompressQuicklyLabel));

    /// <summary>Puts the selected items in a new archive beside them, with the remembered choices and without questions.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CompressQuicklyAsync()
    {
        string[] paths = [.. Start.SelectedItems.Select(i => i.Path)];
        if (paths.Length > 0)
        {
            var request = new CompressRequest(QuickTarget(paths), QuickFormat.Id, Settings.Strength, password: null, encryptNames: false)
            {
                SkipSystemFiles = Settings.SkipSystemFiles,
                DeleteOriginals = Settings.TrashOriginals == TrashMode.Always,
                AskAboutOriginals = Settings.TrashOriginals == TrashMode.Ask,
                ShowWhenDone = Settings.ShowAfterCreate,
            };
            await CreateAsync(paths, request, show: false);
        }
    }

    /// <summary>Asks for the settings of a new archive for the selected items, starting with those of a preset.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CompressWithPresetAsync(CompressPreset preset) => CompressAsync([.. Start.SelectedItems.Select(i => i.Path)], preset);

    // A format for one file, or that of a plugin that is gone, does not fit everything.
    private IOutputFormat QuickFormat => Extensions.Formats.FirstOrDefault(f => f.Id == Settings.Format && !f.HoldsOneFile) ?? Extensions.Formats[0];

    /// <summary>A name that no file has yet.</summary>
    private string QuickTarget(IReadOnlyList<string> paths)
    {
        string path = SuggestArchivePath(paths), extension = QuickFormat.Extension, target = $"{path}.{extension}";
        for (int number = 2; Path.Exists(target); number++)
        {
            target = $"{path} ({number}).{extension}";
        }

        return target;
    }

    private async Task CompressAsync(IReadOnlyList<string> paths, CompressPreset? preset = null)
    {
        if (paths.Count == 0 || IsBusy || _disposed)
        {
            return;
        }

        string items = paths.Count == 1 ? Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0])) : CountItems(paths.Count);
        if (await _dialogs.AskCompressAsync(SuggestArchivePath(paths), items, paths is [var only] && File.Exists(only) ? only : null, preset) is { } request)
        {
            await CreateAsync(paths, request, show: true);
        }
    }

    /// <summary>Creates an archive.</summary>
    /// <param name="paths">What to put in it.</param>
    /// <param name="request">The choices.</param>
    /// <param name="show">Open it when done. Otherwise it is only selected in the list.</param>
    private async Task CreateAsync(IReadOnlyList<string> paths, CompressRequest request, bool show)
    {
        if (Extensions.Formats.FirstOrDefault(f => f.Id == request.Format) is not { } format)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("errors.create.unknownFormat.title"), Tr.Get("errors.create.unknownFormat.message", request.Format));
            return;
        }

        IArchiveEncryption? outer = null;
        if (request.OuterEncryption is { } id)
        {
            outer = Extensions.Encryptions.FirstOrDefault(e => e.Id == id);
            if (outer is null)
            {
                await _dialogs.ShowMessageAsync(Tr.Get("errors.create.unknownEncryption.title"), Tr.Get("errors.create.unknownEncryption.message", id));
                return;
            }

            if (request.VolumeBytes is not null || string.IsNullOrEmpty(request.Password))
            {
                await _dialogs.ShowMessageAsync(Tr.Get("errors.create.cannotEncrypt.title"), request.VolumeBytes is not null
                    ? Tr.Get("errors.create.cannotEncrypt.split")
                    : Tr.Get("errors.create.cannotEncrypt.noPassword"));
                return;
            }
        }

        // The file to open afterwards: a split archive has no file with the plain name, and an outer encryption adds to it.
        string target = Path.GetFullPath(request.VolumeBytes is not null ? SplitFile.PartPath(request.Path, 1)
            : outer is null ? request.Path : $"{request.Path}.{outer.Extension}");
        string name = Path.GetFileName(target);
        bool exists = File.Exists(target);
        if (exists && request.Existing != ExistingArchive.Replace && request is { VolumeBytes: null, SelfExtracting: false } && outer is null)
        {
            await AddToExistingAsync(paths, request, target);
            return;
        }

        if (exists && !await _dialogs.ConfirmAsync(Tr.Get("dialogs.replace.archive.title"), Tr.Get("dialogs.replace.message", name), Tr.Get("common.actions.replace")))
        {
            return;
        }

        if (await ScanAsync(paths, string.Empty, target) is not { } scan)
        {
            return;
        }

        string whole = Path.GetFullPath(request.Path);
        IReadOnlyList<SourceItem> sources = [.. WithoutSystemFiles(scan, request).Where(i => !(request.VolumeBytes is not null && SplitFile.IsPartOf(i.DiskPath, whole)))];
        OperationSummary? summary = null;
        Func<Task>? reopen = CloseToReplace(target);
        bool completed = await RunAsync(Tr.Get("status.busy.creating", name), (progress, token) =>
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

        if (format.CanOpen && show)
        {
            await OpenPathAsync(target, request.Password, string.Empty);
        }
        else if (!show)
        {
            await Start.ShowFileAsync(target);
        }
        else
        {
            await Start.RefreshAsync();
        }

        await ShowResultAsync(n => Tr.Get("status.done.compressed", n), summary!.SucceededCount, [.. scan.Issues, .. summary.Issues],
            n => Tr.Get("status.done.compressedInto", n, name));
        await FinishAsync(paths, request, target, hasEverything: scan.Issues.Count + summary.Issues.Count == 0, isShown: show);
    }

    /// <summary>Opens an archive that is there already, and adds files to it instead of replacing it.</summary>
    private async Task AddToExistingAsync(IReadOnlyList<string> paths, CompressRequest request, string target)
    {
        if (await ScanAsync(paths, string.Empty, target) is not { } scan)
        {
            return;
        }

        await OpenPathAsync(target, request.Password, string.Empty);
        if (OutermostPath != target)
        {
            return;
        }

        if (!CanEdit)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("errors.title"), Tr.Get("errors.engine.notEditable"));
            return;
        }

        if (request.Password is not null && !_archive!.IsEncrypted)
        {
            // The files would not get the password the user expects, or only some of them would.
            await _dialogs.ShowMessageAsync(Tr.Get("errors.create.cannotEncrypt.title"), Tr.Get("errors.create.cannotEncrypt.existing", Path.GetFileName(target)));
            return;
        }

        var edit = new ArchiveEdit
        {
            Add = [.. WithoutSystemFiles(scan, request)],
            OnlyNewer = request.Existing == ExistingArchive.AddNewer,
            Settings = request,
        };
        if (await EditAsync(n => Tr.Get("status.busy.adding", n), edit) is { } summary)
        {
            await ShowResultAsync(n => Tr.Get("status.done.added", n), summary.SucceededCount, [.. scan.Issues, .. summary.Issues]);
            await FinishAsync(paths, request, target, hasEverything: scan.Issues.Count + summary.Issues.Count == 0, isShown: true);
        }
    }

    /// <summary>Does what the user wants to happen after an archive was written.</summary>
    /// <param name="paths">The originals.</param>
    /// <param name="request">The choices.</param>
    /// <param name="target">The new archive.</param>
    /// <param name="hasEverything">False if something could not be added.</param>
    /// <param name="isShown">True if the archive was opened after it was written.</param>
    private async Task FinishAsync(IReadOnlyList<string> paths, CompressRequest request, string target, bool hasEverything, bool isShown)
    {
        await TestAndCleanUpAsync(paths, request, target, hasEverything, isShown);
        if (request.ShowWhenDone && !_disposed)
        {
            await _dialogs.RevealAsync(target);
        }
    }

    /// <summary>Tests the new archive, and moves the originals to the trash if the user wants that.</summary>
    /// <param name="paths">The originals.</param>
    /// <param name="request">The choices.</param>
    /// <param name="target">The new archive.</param>
    /// <param name="hasEverything">False if something could not be added.</param>
    /// <param name="isShown">True if the archive was opened after it was written.</param>
    private async Task TestAndCleanUpAsync(IReadOnlyList<string> paths, CompressRequest request, string target, bool hasEverything, bool isShown)
    {
        // An archive inside one of the folders would go to the trash with it.
        bool isInside = paths.Any(p => target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase));
        bool mayDelete = hasEverything && !isInside && request.Existing != ExistingArchive.AddNewer;
        if (!request.DeleteOriginals && !(request.AskAboutOriginals && mayDelete && !_disposed && await _dialogs.ConfirmAsync(
            Tr.Get("dialogs.trash.title"), Tr.Get("dialogs.trash.originals", Path.GetFileName(target)), Tr.Get("dialogs.trash.button"))))
        {
            if (request.TestAfterCreate && OutermostPath == target)
            {
                await TestAsync();
            }

            return;
        }

        if (!hasEverything || isInside || !await (isShown ? ShownPassesTestAsync(target) : PassesTestAsync(target)))
        {
            if (!_disposed)
            {
                await _dialogs.ShowMessageAsync(Tr.Get("errors.trash.title"),
                    isInside ? Tr.Get("errors.trash.isInside") : Tr.Get("errors.trash.incomplete"));
            }

            return;
        }

        if (await _dialogs.MoveToTrashAsync(paths) is { } problem)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("errors.trash.title"), problem);
        }
        else
        {
            Status = Tr.Get("status.done.originalsInTrash", Path.GetFileName(target));
        }

        await Start.RefreshAsync();
    }

    private async Task<bool> ShownPassesTestAsync(string path) => OutermostPath == path && await PassesTestAsync(_archive!);

    /// <summary>Tests a new archive without a password that is not shown.</summary>
    private async Task<bool> PassesTestAsync(string path)
    {
        bool passed = false;
        return await RunAsync(Tr.Get("status.busy.testing", Path.GetFileName(path)), (progress, token) =>
        {
            using SevenZipArchive archive = _library.Value.Open(path, null, token);
            passed = !archive.HasErrors && archive.Test(null, progress, token).IsSuccess;
        }) && passed && !_disposed;
    }

    /// <summary>Unpacks everything without writing it. Returns false if anything is wrong, or if the user stopped it.</summary>
    private async Task<bool> PassesTestAsync(SevenZipArchive archive)
    {
        OperationSummary? summary = null;
        return await RunAsync(Tr.Get("status.busy.testing", NameOf(archive)), (progress, token) =>
        {
            try
            {
                summary = archive.Test(null, progress, token);
            }
            catch (ArchivePasswordException)
            {
                // Then it did not pass.
            }
        }) && summary is { IsSuccess: true } && !archive.HasErrors && !_disposed;
    }

    /// <summary>Writes, changes or removes the comment of the open archive.</summary>
    [RelayCommand(CanExecute = nameof(CanEditComment))]
    private async Task EditCommentAsync()
    {
        string old = _archive!.Comment ?? string.Empty;
        if (await _dialogs.AskCommentAsync(old) is not { } comment || comment == old || !CanEditComment)
        {
            return;
        }

        comment = string.IsNullOrWhiteSpace(comment) ? string.Empty : comment;
        if (await EditAsync(n => Tr.Get("status.busy.commenting", n), (archive, progress, token) =>
        {
            archive.SetComment(comment, progress, token);
            return new OperationSummary(1, []);
        }, needsPassword: false) is not null)
        {
            Status = comment.Length == 0 ? Tr.Get("status.done.commentRemoved") : Tr.Get("status.done.commentSaved");
        }
    }

    private bool CanEditComment => CanEdit && _archive!.CanSetComment;

    private static IEnumerable<SourceItem> WithoutSystemFiles(SourceScan scan, CompressRequest request) =>
        scan.Items.Where(i => !(request.SkipSystemFiles && IsSystemFile(i)));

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
        // Others who can read the target's folder must not see the plain archive in the meantime.
        CreatePrivateFolder(folder);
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
        if (!await RunAsync(Tr.Get("status.busy.readingFiles"), (_, token) => scan = SourceScan.Run(paths, folder, exclude, token)) || _disposed)
        {
            return null;
        }

        if (scan!.Items.Count == 0)
        {
            Status = string.Empty;
            await _dialogs.ShowMessageAsync(Tr.Get("errors.create.nothingToAdd.title"), Tr.Get("errors.create.nothingToAdd.message"), [.. scan.Issues.Select(i => i.Describe())]);
            return null;
        }

        return scan;
    }

    /// <summary>Applies changes, asking for the password when needed, and shows the updated archive in the same folder.</summary>
    /// <returns>The outcome, or null if the archive was not changed.</returns>
    private Task<OperationSummary?> EditAsync(Func<string, string> activity, ArchiveEdit edit) =>
        EditAsync(activity, (archive, progress, token) => archive.Update(edit, progress, token), needsPassword: true);

    private async Task<OperationSummary?> EditAsync(Func<string, string> activity,
        Func<SevenZipArchive, IProgress<OperationProgress>, CancellationToken, OperationSummary> change, bool needsPassword)
    {
        SevenZipArchive archive = _archive!;
        string name = Path.GetFileName(archive.FilePath);
        string folder = CurrentFolder!.FullPath;
        bool? wrongPassword = needsPassword && archive is { IsEncrypted: true, Password: null } ? false : null;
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

            bool completed = await RunAsync(activity(name), (progress, token) =>
            {
                try
                {
                    summary = change(archive, progress, token);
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
        return Path.Combine(folder, name.Length == 0 ? Tr.Get("dialogs.compress.defaultName") : name);
    }

    /// <summary>Says in the status that the second pass of the bar is the encryption.</summary>
    private sealed class EncryptingProgress(IProgress<OperationProgress> progress) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => progress.Report(value with { CurrentPath = Tr.Get("status.busy.encrypting"), CurrentCompleted = value.Completed, CurrentTotal = value.Total });
    }
}