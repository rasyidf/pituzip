using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Links;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

/// <summary>Opens an archive, browses its folders and extracts or tests its items.</summary>
public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    // The archive that may use a lot of memory, because the user said so.
    private SevenZipArchive? _memoryAllowedFor;

    private const string AppName = "PituZip";
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(100);

    private readonly IDialogService _dialogs;
    private readonly Lazy<SevenZipLibrary> _library;
    private SevenZipArchive? _archive;
    private readonly PasswordBook? _passwords;
    private CancellationTokenSource? _cancellation;
    private bool _disposed;

    // Open unless the user holds the work.
    private readonly ManualResetEventSlim _gate = new(initialState: true);

    /// <summary>Creates the view model. The engine is loaded when it is first needed.</summary>
    public MainWindowViewModel(IDialogService dialogs, Lazy<SevenZipLibrary> library, StartPageViewModel start, AppSettings settings,
        ExtensionRegistry? extensions = null, TimeProvider? time = null, PasswordBook? passwords = null)
    {
        _dialogs = dialogs;
        _library = library;
        _passwords = passwords;
        Start = start;
        Settings = settings;
        Progress = new ProgressViewModel(time ?? TimeProvider.System) { Result = () => Settings.KeepProgressWindow && !_disposed ? Status : null };
        Extensions = extensions ?? ExtensionRegistry.CreateBuiltIn();
        _encryptionExtensions = [.. Extensions.Encryptions.Select(e => TryRead(() => e.Extension)).OfType<string>().Where(e => e.Length > 0)];
        start.EncryptionExtensions = _encryptionExtensions;
        CurrentView = FindView(settings.View);
        IsExplorer = settings.Startup == StartupView.LastUsed ? settings.UsedExplorer : settings.Startup == StartupView.Explorer;
        Details = CreateDetails();
        start.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(StartPageViewModel.SelectedItems) or nameof(StartPageViewModel.Items) or nameof(StartPageViewModel.CurrentPath))
            {
                UpdateDetails();
            }

            OnStartChanged(e.PropertyName);
        };
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.View) && FindView(settings.View) is { } view && view != CurrentView)
            {
                SetView(view);
            }
            else if (e.PropertyName == nameof(AppSettings.ShowStatusBar))
            {
                OnPropertyChanged(nameof(IsStatusVisible));
            }
        };
        Progress.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProgressViewModel.CanOpenWindow))
            {
                OnPropertyChanged(nameof(IsStatusVisible));
            }
        };
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasArchive), nameof(Items), nameof(Breadcrumbs), nameof(IsFolderEmpty),
        nameof(IsSearching), nameof(EmptyText), nameof(IsNested), nameof(DropActionText), nameof(EditTip), nameof(CanEdit),
        nameof(IsStatusVisible), nameof(IsArchiveShown), nameof(IsDiskShown), nameof(Address), nameof(OpenArchiveText),
        nameof(ExtractHereLabel), nameof(TestHereLabel), nameof(IsDamaged), nameof(IsProgramShown),
        nameof(RenameTip), nameof(DeleteTip), nameof(ConvertTip), nameof(RescueTip), nameof(ChecksumTip), nameof(RevealTip), nameof(CanReadFile))]
    [NotifyCanExecuteChangedFor(nameof(RevealCommand), nameof(ChecksumCommand), nameof(AllChecksumsCommand), nameof(CreateChecksumFileCommand),
        nameof(TestProgramCommand), nameof(CloseCommand), nameof(UpCommand), nameof(GoUpCommand), nameof(ExtractHereCommand),
        nameof(TestHereCommand), nameof(ExtractCommand), nameof(TestCommand), nameof(AddFilesCommand),
        nameof(AddFoldersCommand), nameof(RenameCommand), nameof(DeleteCommand), nameof(PreviewCommand), nameof(OpenInDefaultAppCommand), nameof(CopyCommand), nameof(PasteCommand),
        nameof(ConvertCommand), nameof(EditCommentCommand), nameof(RescueCommand), nameof(SearchInFilesCommand))]
    public partial ArchiveNode? CurrentFolder { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExtractLabel), nameof(ExtractHereLabel))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(DeleteCommand), nameof(PreviewCommand), nameof(OpenInDefaultAppCommand), nameof(CopyCommand))]
    [NotifyPropertyChangedFor(nameof(CanPreview), nameof(CanOpenInDefaultApp), nameof(CanOpenSelected), nameof(HasItemsSelected), nameof(HasOneItemSelected), nameof(ExtractItemsLabel), nameof(TestItemsLabel))]
    public partial IReadOnlyList<ArchiveNode> SelectedItems { get; set; } = [];

    /// <summary>Raised when another archive from the disk is shown, but not for archives inside it or after an edit.</summary>
    public event EventHandler? ArchiveOpened;

    /// <summary>True if something in the archive is selected.</summary>
    public bool HasItemsSelected => SelectedItems.Count > 0;

    /// <summary>True if exactly one item in the archive is selected.</summary>
    public bool HasOneItemSelected => SelectedItems.Count == 1;

    /// <summary>Says how much of the open archive the extract command takes.</summary>
    public string ExtractItemsLabel => SelectedItems.Count switch { 0 => Tr.Get("ribbon.buttons.extractAllAsk"), 1 => Tr.Get("common.actions.extractAsk"), int n => Tr.Get("ribbon.buttons.extractSome", n) };

    /// <summary>Says how much of the open archive the test command takes.</summary>
    public string TestItemsLabel => SelectedItems.Count switch { 0 => Tr.Get("ribbon.buttons.testAll"), 1 => Tr.Get("common.actions.test"), int n => Tr.Get("ribbon.buttons.testSome", n) };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanEdit), nameof(CanReadFile), nameof(IsStatusVisible), nameof(StatusFacts))]
    [NotifyCanExecuteChangedFor(nameof(ShowStartCommand), nameof(ShowExplorerCommand), nameof(GoUpCommand), nameof(GoToCommand),
        nameof(ExtractHereCommand), nameof(TestHereCommand), nameof(CloseCommand), nameof(OpenRecentCommand), nameof(OpenDiskItemCommand),
        nameof(CompressSelectedCommand), nameof(ExtractSelectedCommand), nameof(TestSelectedCommand), nameof(OpenCommand), nameof(OpenFromLinkCommand), nameof(UpCommand), nameof(NavigateCommand), nameof(OpenItemCommand), nameof(OpenAsArchiveCommand),
        nameof(ChecksumCommand), nameof(AllChecksumsCommand), nameof(CreateChecksumFileCommand), nameof(CheckChecksumFileCommand), nameof(SetViewCommand), nameof(ToggleFlatCommand), nameof(ExtractCommand),
        nameof(TestCommand), nameof(TestProgramCommand), nameof(CancelCommand), nameof(TogglePauseCommand), nameof(NewFromFilesCommand), nameof(NewFromFoldersCommand),
        nameof(AddFilesCommand), nameof(AddFoldersCommand), nameof(RenameCommand), nameof(DeleteCommand),
        nameof(PreviewCommand), nameof(OpenInDefaultAppCommand), nameof(CopyCommand), nameof(PasteCommand), nameof(AnalyzeCommand), nameof(ShowPropertiesCommand),
        nameof(CompressQuicklyCommand), nameof(CompressWithPresetCommand), nameof(EditAddressCommand), nameof(GoToAddressCommand), nameof(ConvertCommand), nameof(EditCommentCommand), nameof(RescueCommand), nameof(SearchInFilesCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; } = AppName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStatusVisible), nameof(StatusText))]
    public partial string Status { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial double ProgressPercent { get; private set; }

    [ObservableProperty]
    public partial bool IsProgressUnknown { get; private set; } = true;

    /// <summary>Details of running work, for the progress window.</summary>
    public ProgressViewModel Progress { get; }

    /// <summary>Folders and files on disk, places and recent archives.</summary>
    public StartPageViewModel Start { get; }

    /// <summary>Remembered choices.</summary>
    public AppSettings Settings { get; }

    /// <summary>What the built-in modules and plugins add to the app.</summary>
    public ExtensionRegistry Extensions { get; }

    /// <summary>
    /// The start page only needs a status bar when there is something to say. If the user hides it, it still comes back for
    /// long work without a window, as that could not be seen or cancelled otherwise.
    /// </summary>
    public bool IsStatusVisible => Settings.ShowStatusBar ? IsExplorer || HasArchive || IsBusy || Status.Length > 0 : Progress.CanOpenWindow;

    /// <summary>True while an archive is shown. Those of a batch are not.</summary>
    public bool HasArchive => CurrentFolder is not null && _batch is null;

    /// <summary>Extracting asks first if it needs more bytes than this: half of the memory, but at most 4 GB.</summary>
    internal long MemoryLimit { get; set; } = MemoryEstimate.DefaultLimit;

    // Less than the computer has if the system limits this app.
    private static long InstalledMemory => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

    /// <summary>True when no operation is running.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>Content of the current folder, or what the search found.</summary>
    public IReadOnlyList<ArchiveNode> Items => _found ?? _listed;

    /// <summary>True if there is nothing to list in the open archive.</summary>
    public bool IsFolderEmpty => HasArchive && Items.Count == 0;

    /// <summary>Folders from the root of the outermost archive down to the current one.</summary>
    public IReadOnlyList<Crumb> Breadcrumbs => CurrentFolder is null
        ? []
        : [.. _outer.Select(o => o.Folder).Append(CurrentFolder).SelectMany(f => f.PathFromRoot()).Select((n, i) => new Crumb(n, i == 0))];

    /// <summary>Label of the extract button; it shows whether the selection or everything is extracted.</summary>
    public string ExtractLabel => SelectedItems.Count == 0 ? Tr.Get("ribbon.buttons.extractAll") : Tr.Get("ribbon.buttons.extractSelected", SelectedItems.Count);

    private bool CanWorkOnArchive => IsIdle && IsArchiveShown;

    private bool CanGoUp => IsIdle && (CurrentFolder?.Parent is not null || HasOuter);

    /// <summary>Opens an archive and shows its root folder. On failure the current archive stays open.</summary>
    public Task OpenPathAsync(string path) => _batch is null ? OpenPathAsync(path, password: null, folder: string.Empty) : Task.CompletedTask;

    /// <param name="path">The archive.</param>
    /// <param name="password">Password, if known.</param>
    /// <param name="folder">The folder in the archive to show.</param>
    /// <param name="nested">The file comes from the open archive, which stays open around it.</param>
    private async Task OpenPathAsync(string path, string? password, string folder, bool nested = false)
    {
        if (IsBusy || _disposed)
        {
            return;
        }

        string name = Path.GetFileName(path);
        string previousStatus = Status;
        IArchiveEncryption? encryption = null;
        if (Extensions.Encryptions.Count > 0
            && (!await RunAsync(Tr.Get("status.busy.opening", name), (_, token) => encryption = FindEncryption(e => EncryptedFile.Find(path, [e]) is not null, token)) || _disposed))
        {
            Status = previousStatus;
            return;
        }

        if (encryption is null)
        {
            await OpenArchiveAsync(path, source: null, password, folder, nested, previousStatus);
            return;
        }

        if (await DecryptToTemporaryAsync(encryption, path, password, previousStatus) is not var (copy, source))
        {
            return;
        }

        try
        {
            // The password was for the encryption around the archive. One of the archive itself is asked separately.
            await OpenArchiveAsync(copy, source, password: null, folder, nested, previousStatus);
        }
        finally
        {
            if (!IsOpen(copy))
            {
                TemporaryFolder.DeleteQuietly(Path.GetDirectoryName(copy)!);
            }
        }
    }

    /// <param name="file">The archive file to read.</param>
    /// <param name="source">What the user opened, if that is not <paramref name="file"/>.</param>
    /// <param name="password">Password, if known.</param>
    /// <param name="folder">The folder in the archive to show.</param>
    /// <param name="nested">The file comes from the open archive, which stays open around it.</param>
    /// <param name="previousStatus">Shown again if the archive is not opened.</param>
    /// <param name="stream">Read instead of the file, which is then only a name. Stays open if this fails.</param>
    /// <returns>True if the archive is open.</returns>
    private async Task<bool> OpenArchiveAsync(string file, ArchiveSource? source, string? password, string folder, bool nested,
        string previousStatus, HttpRangeStream? stream = null)
    {
        string name = Path.GetFileName(source?.Path ?? file);
        PasswordFinder finder = FindPasswordFor(Path.GetFileName(file));
        while (!_disposed)
        {
            SevenZipArchive? opened = null;
            ArchiveNode? root = null;
            bool? passwordWasWrong = null;
            void Read(CancellationToken token)
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    opened = stream is null ? _library.Value.Open(file, password, token)
                        : _library.Value.Open(stream, file, isDownloaded: true, password, token);
                    root = ArchiveNode.Build(name, opened.Entries);
                    if (source is not null && token.IsCancellationRequested)
                    {
                        opened.Dispose();
                        token.ThrowIfCancellationRequested();
                    }
                }
                catch (ArchivePasswordException e)
                {
                    passwordWasWrong = e.WasProvided;
                }
                catch (UnsupportedArchiveException) when (source is not null)
                {
                    // Name the file the user knows, not the temporary copy.
                    throw new UnsupportedArchiveException(nested ? name : source.Path);
                }
            }

            bool completed = await RunAsync(Tr.Get("status.busy.opening", name), (_, token) =>
            {
                if (source is null)
                {
                    Read(token);
                    return;
                }

                // Dispose waits for this, so that it can delete the decrypted copy.
                lock (_copyLock)
                {
                    Read(token);
                }
            });

            if (completed && opened is not null && !_disposed)
            {
                Show(opened, root!, folder, nested, source);
                await finder.AcceptAsync();
                await OpenOnlyTarAsync();
                return true;
            }

            opened?.Dispose();
            if (passwordWasWrong is not { } wrong || _disposed
                || (password = await finder.NextAsync(wrong)) is null)
            {
                Status = previousStatus;
                return false;
            }
        }

        return false;
    }

    /// <summary>Shows a folder of the open archive, or of one of the archives around it. Files are ignored.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Navigate(ArchiveNode? node)
    {
        if (node is { IsDirectory: true })
        {
            while (HasOuter && CurrentFolder!.PathFromRoot()[0] != node.PathFromRoot()[0])
            {
                LeaveNested();
            }

            ShowFolder(node);
        }
    }

    /// <summary>Goes to the folder above; from the root of an archive inside another one, back to that one.</summary>
    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private void Up() => Navigate(CurrentFolder!.Parent ?? _outer[^1].Folder);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenAsync()
    {
        if (await _dialogs.PickArchiveAsync() is { } path)
        {
            await OpenPathAsync(path);
        }
    }

    [RelayCommand(CanExecute = nameof(CanWorkOnArchive))]
    private async Task ExtractAsync()
    {
        SevenZipArchive archive = _archive!;
        ArchiveEntry[] entries = SelectedEntries(archive);
        string items = SelectedItems.Count == 0 ? Tr.Get("dialogs.extract.everything")
            : Tr.Count("common.count.selectedItems", SelectedItems.Count);
        string suggested = SuggestDestination();
        if (Settings.ExtractTo == ExtractTarget.LastUsed && Directory.Exists(Settings.LastExtractFolder))
        {
            suggested = Path.Combine(Settings.LastExtractFolder, Path.GetFileName(suggested));
        }

        if (await _dialogs.AskExtractAsync(suggested, items, archive.Password is null && entries.Any(e => e.IsEncrypted),
            fromLink: Link is not null) is not { } request)
        {
            return;
        }

        // The folder for this archive is of no use for the next one, but the one around it is.
        Settings.LastExtractFolder = Path.GetFileName(request.Destination) == Path.GetFileName(suggested)
            ? Path.GetDirectoryName(request.Destination) : request.Destination;
        Extraction outcome = await ExtractToAsync(entries, request, new OverwriteQuestions(_dialogs));
        if (outcome == Extraction.Stopped)
        {
            return;
        }

        await TrashShownArchiveAsync(request.TrashArchive, outcome);
        if (request.OpenFolder && !_disposed)
        {
            await _dialogs.OpenFolderAsync(request.Destination);
        }
    }

    /// <summary>Extracts items of the open archive as the user chose.</summary>
    private async Task<Extraction> ExtractToAsync(ArchiveEntry[] entries, ExtractRequest request, OverwriteQuestions questions)
    {
        SevenZipArchive archive = _archive!;
        var filter = new NameFilter(request.Include, request.Exclude);
        if (!filter.IsEmpty && (entries = [.. entries.Where(filter.Matches)]).Length == 0)
        {
            await ReportAsync(Tr.Get("errors.extract.nothing.title"), Tr.Get("errors.extract.nothing.message"));
            return Extraction.Stopped;
        }

        archive.Password = request.Password ?? archive.Password;
        var options = new ExtractOptions
        {
            Overwrite = request.Overwrite,
            Paths = request.Paths,
            BaseFolder = CurrentFolder!.FullPath,
            AvoidDuplicateRoot = request.AvoidDuplicateRoot,
        };
        int problems = 0, wrongPasswords = 0;
        bool finished = await ProcessAsync(archive, entries, n => Tr.Get("status.busy.extracting", n), n => Tr.Get("status.done.extracted", n),
            (batch, progress, token) =>
            {
                OperationSummary summary = archive.Extract(request.Destination, options with { Ask = q => questions.Ask(q, token) }, batch, progress, token);

                // Items with a wrong password are tried again, and only then count as problems.
                problems += summary.Issues.Count(i => i.Status != EntryStatus.WrongPassword);
                wrongPasswords = summary.Issues.Count(i => i.Status == EntryStatus.WrongPassword);
                return summary;
            },
            n => Tr.Get("status.done.extractedTo", n, request.Destination));
        return !finished ? Extraction.Stopped
            : problems + wrongPasswords == 0 && entries.Length == archive.Entries.Count && request.Paths == PathMode.Full && !HasClashingNames(entries)
                ? Extraction.Complete : Extraction.Partial;
    }

    /// <summary>True if two files have names that are the same for some disks, so that one may have replaced the other.</summary>
    private static bool HasClashingNames(IReadOnlyCollection<ArchiveEntry> entries)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return entries.Any(e => !e.IsDirectory && !names.Add(e.Path));
    }

    /// <summary>
    /// The files on disk of the open archive, if what was extracted from it is all that is in them. For a tar.gz, the shown archive
    /// is the only thing inside the one on disk. Null if there is more around it, if it is damaged, or if it may have been replaced.
    /// </summary>
    private IReadOnlyList<string>? WholeFilesOnDisk()
    {
        if (_archive is not { HasErrors: false } shown || _outer.Any(o => o.Archive is not { HasErrors: false, Entries.Count: 1 }))
        {
            return null;
        }

        SevenZipArchive outermost = HasOuter ? _outer[0].Archive : shown;
        IReadOnlyList<string> files = SourceOf(outermost) is { } source ? [source.Path] : outermost.FilePaths;

        // A file with the name of the archive may have taken its place.
        return shown.Entries.Any(e => files.Any(f => Path.GetFileName(e.Path).Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase))) ? null : files;
    }

    /// <summary>Moves the open archive to the trash after extracting, if the user wants that and nothing is missing.</summary>
    private async Task TrashShownArchiveAsync(TrashMode mode, Extraction outcome)
    {
        if (mode == TrashMode.Never || _disposed || Link is not null)
        {
            return;
        }

        IReadOnlyList<string>? files = outcome == Extraction.Complete ? WholeFilesOnDisk() : null;
        if (files is null)
        {
            Status = mode == TrashMode.Always ? Tr.Get("status.archiveKept", Status) : Status;
            return;
        }

        if (!await MayTrashAsync(mode, Path.GetFileName(OutermostPath!)))
        {
            return;
        }

        // Windows does not move a file that is in use.
        string folder = Path.GetDirectoryName(OutermostPath!)!;
        string status = Status;
        CloseArchive();
        Status = status;
        await MoveArchivesToTrashAsync(files);
        await Start.NavigateAsync(folder);
    }

    private async Task<bool> MayTrashAsync(TrashMode mode, string what) => mode == TrashMode.Always
        || await _dialogs.ConfirmAsync(Tr.Get("dialogs.trash.title"), Tr.Get("dialogs.trash.archive", what), Tr.Get("dialogs.trash.button"));

    private async Task MoveArchivesToTrashAsync(IReadOnlyList<string> files)
    {
        if (await _dialogs.MoveToTrashAsync(files) is { } problem)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("errors.trash.archiveKept"), problem);
        }
        else
        {
            Status = Tr.Get("status.archiveInTrash", Status);
        }
    }

    /// <summary>How extracting ended.</summary>
    private enum Extraction
    {
        /// <summary>It did not start, or the user stopped it.</summary>
        Stopped,

        /// <summary>It ended, but not everything that the archive has is on the disk.</summary>
        Partial,

        /// <summary>Everything that the archive has is on the disk.</summary>
        Complete,
    }

    [RelayCommand(CanExecute = nameof(CanWorkOnArchive))]
    private Task TestAsync()
    {
        SevenZipArchive archive = _archive!;
        return TestAsync(archive, SelectedEntries(archive));
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel()
    {
        Resume();
        Status = Tr.Get("status.cancelling");
        Progress.ShowCancelling();
        _cancellation?.Cancel();
    }

    /// <summary>Holds the running work, or goes on with it. What was written so far stays, and the memory stays in use.</summary>
    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void TogglePause()
    {
        bool pause = !Progress.IsPaused;
        Progress.SetPaused(pause);
        if (pause)
        {
            _gate.Reset();
            Status = Progress.Summary;
        }
        else
        {
            Status = Progress.Heading;
            _gate.Set();
        }
    }

    /// <summary>Opens the progress window again after the user closed it.</summary>
    [RelayCommand]
    private void ShowProgress() => Progress.IsWindowOpen = true;

    /// <summary>Cancels any running operation, waits for it to clean up, and closes the archive.</summary>
    public void Dispose()
    {
        _disposed = true;
        _cancellation?.Cancel();
        StopInspecting();

        // A decryption that is still running would keep its copy from being deleted.
        if (_copyLock.TryEnter(TimeSpan.FromSeconds(10)))
        {
            _copyLock.Exit();
        }

        _archive?.Dispose();
        _archive = null;
        CloseOuter();
        _temporary?.Dispose();
    }

    /// <summary>
    /// Runs extract or test, asking for a password when needed. After a wrong password only the
    /// items that failed because of it are tried again. Returns false if it was stopped before the end.
    /// </summary>
    /// <param name="archive">The archive.</param>
    /// <param name="entries">The items to work on.</param>
    /// <param name="activity">Says what happens, for the name of the archive.</param>
    /// <param name="done">Says what was done, for a number of items.</param>
    /// <param name="operation">The work.</param>
    /// <param name="success">Says what was done if there were no problems, if that is something else.</param>
    private async Task<bool> ProcessAsync(SevenZipArchive archive, ArchiveEntry[] entries, Func<string, string> activity, Func<string, string> done,
        Func<IEnumerable<ArchiveEntry>, IProgress<OperationProgress>, CancellationToken, OperationSummary> operation, Func<string, string>? success = null)
    {
        string name = NameOf(archive);
        if (!await AllowsMemoryAsync(archive, entries, name) || !await AllowsFetchingAsync(archive, entries, name))
        {
            Status = Tr.Get("status.cancelled");
            return false;
        }

        var issues = new List<EntryIssue>();
        int succeeded = 0;

        // Ask up front: starting without a password would stop partway, after some files were written.
        bool needsPassword = archive.Password is null && entries.Any(e => e.IsEncrypted);
        bool wasWrong = false;
        PasswordFinder finder = FindPasswordFor(Path.GetFileName(archive.FilePath));
        int encrypted = entries.Count(e => e.IsEncrypted);
        while (true)
        {
            if (needsPassword)
            {
                if (await finder.NextAsync(wasWrong) is not { } password)
                {
                    // Saved passwords that did not fit are no reason to list every item as a problem.
                    if (!wasWrong || (!finder.UserWasWrong && entries.Length >= encrypted))
                    {
                        Status = wasWrong ? Tr.Get("status.cancelled") : Status;
                        return false;
                    }

                    break;
                }

                archive.Password = password;
            }

            OperationSummary? summary = null;
            ArchiveEntry[] batch = entries;
            bool completed = await RunAsync(activity(name), (progress, token) =>
            {
                try
                {
                    summary = operation(batch, progress, token);
                }
                catch (ArchivePasswordException)
                {
                    // The format did not mark its items as encrypted.
                }
            });
            if (!completed || _disposed)
            {
                return false;
            }

            needsPassword = true;
            if (summary is null)
            {
                continue;
            }

            succeeded += summary.SucceededCount;
            issues.RemoveAll(i => i.Status == EntryStatus.WrongPassword);
            issues.AddRange(summary.Issues);
            entries = [.. summary.Issues.Where(i => i.Status == EntryStatus.WrongPassword).Select(i => i.Entry!)];
            if (entries.Length == 0)
            {
                await finder.AcceptAsync();
                break;
            }

            archive.Password = null;
            wasWrong = true;
        }

        if (_batch is null)
        {
            NoteDamage(archive, issues, succeeded);
        }

        await ShowResultAsync(done, succeeded, issues, success);
        return true;
    }

    /// <summary>
    /// Asks before work that needs a lot of memory, as a small archive can claim any amount. Asks once for each open archive.
    /// </summary>
    private async Task<bool> AllowsMemoryAsync(SevenZipArchive archive, ArchiveEntry[] entries, string name)
    {
        long needed = MemoryEstimate.ToExtract(entries);
        if (needed <= MemoryLimit || _memoryAllowedFor == archive)
        {
            return true;
        }

        string neededText = ArchiveNode.FormatSize(needed);
        if (!await _dialogs.ConfirmAsync(Tr.Get("dialogs.memory.title"),
            Tr.Get("dialogs.memory.message", name, neededText, ArchiveNode.FormatSize(InstalledMemory)), Tr.Get("dialogs.memory.button")))
        {
            _batch?.Add(Tr.Get("errors.batch.needsMemory", neededText));
            return false;
        }

        _memoryAllowedFor = archive;
        return !_disposed;
    }

    private PasswordFinder FindPasswordFor(string fileName) => new(_dialogs, _passwords, fileName);

    private async Task ShowResultAsync(Func<string, string> done, int succeeded, IReadOnlyList<EntryIssue> issues, Func<string, string>? success = null)
    {
        string items = CountItems(succeeded);
        if (issues.Count == 0)
        {
            Status = (success ?? done)(items);
            return;
        }

        Status = $"{done(items)}, {Tr.Count("common.count.problems", issues.Count)}";
        string message = Tr.Get("errors.items.message", items, CountItems(issues.Count));
        string[] details = [.. issues.Select(i => i.Describe())];
        if (_batch is not null || !CanRescue)
        {
            await ReportAsync(Tr.Get("status.finishedWithProblems"), message, details);
        }
        else if (await _dialogs.ShowDamageAsync(Tr.Get("status.finishedWithProblems"), message, details) && CanRescue)
        {
            await RescueAsync();
        }
    }

    /// <summary>Runs work off the UI thread with progress and cancel. Returns false if it failed or was cancelled.</summary>
    /// <param name="status">What it does.</param>
    /// <param name="work">The work.</param>
    /// <param name="countsBytes">False if the progress is a number of files, which may have no total for a while.</param>
    private async Task<bool> RunAsync(string status, Action<IProgress<OperationProgress>, CancellationToken> work, bool countsBytes = true)
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new LatestProgress(_gate, () => Progress.IsGentle, cancellation.Token);
        _lossReason = null;
        _cancellation = cancellation;
        status = _batch?.Prefix + status;
        Status = status;
        ProgressPercent = 0;
        IsProgressUnknown = true;
        Progress.Begin(status, countsBytes);
        IsBusy = true;
        IsEditingAddress = false;
        bool completed = false;
        string error;
        try
        {
            Task task = Task.Run(() => work(progress, cancellation.Token), CancellationToken.None);

            // The engine reports far more often than the screen needs, so sample instead of forwarding.
            while (await Task.WhenAny(task, Task.Delay(ProgressInterval)) != task)
            {
                if (ShowLoss(status))
                {
                    continue;
                }

                if (progress.Value is var value && (value.Total > 0 || !countsBytes) && !cancellation.IsCancellationRequested && !Progress.IsPaused)
                {
                    IsProgressUnknown = value.Total == 0;
                    ProgressPercent = value.Total == 0 ? 0 : Math.Min(100, 100.0 * value.Completed / value.Total);
                    Progress.Update(value, Settings.ShowProgressWindow);
                    string? detail = countsBytes ? value.CurrentPath : Progress.SizeText;
                    Status = string.IsNullOrEmpty(detail) ? status : $"{status} {detail}";
                }
            }

            await task;
            return completed = true;
        }
        catch (OperationCanceledException)
        {
            Status = Tr.Get("status.cancelled");
            if (_batch is not null)
            {
                _batch.IsCancelled = true;
            }

            return false;
        }
        catch (Exception) when (_disposed)
        {
            return false;
        }
        catch (Exception e) when (e is SevenZipException or IOException or UnauthorizedAccessException)
        {
            Status = Tr.Get("status.failed");
            error = e.Message;
        }
        finally
        {
            _cancellation = null;
            Progress.ShowLoss(null, openWindow: false);
            Resume();
            IsBusy = false;
            _ = Progress.EndAsync(completed);
        }

        await ReportAsync(Tr.Get("errors.title"), error);
        return false;
    }

    private void Resume()
    {
        Progress.SetPaused(false);
        _gate.Set();
    }

    private void Show(SevenZipArchive archive, ArchiveNode root, string folder, bool nested, ArchiveSource? source)
    {
        // After an edit, the same archive is only read again.
        bool isNew = !nested && _batch is null && (!IsExplorer || source?.Link is not null || OutermostPath != (source?.Path ?? archive.FilePath));
        if (source is not null)
        {
            _sources.Add(archive, source);
        }

        if (nested)
        {
            _outer.Add((_archive!, CurrentFolder!));
        }
        else
        {
            CloseCurrent();
            if (_batch is null)
            {
                if (source?.Link is null)
                {
                    // Links can be private, so they are not written down.
                    Start.AddRecent(source?.Path ?? archive.FilePath);
                }

                Start.SelectedPlace = null;
                IsExplorer = true;
            }
        }

        _archive = archive;
        ShowFolder(root.FindFolder(folder));
        _ = InspectProgramAsync(archive);
        if (archive.HasErrors)
        {
            Status = Tr.Get("status.damagedArchive", Status);
        }

        if (isNew)
        {
            ArchiveOpened?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ShowFolder(ArchiveNode folder)
    {
        SelectedItems = [];
        SearchText = string.Empty;
        CurrentFolder = folder;
        Title = $"{folder.PathFromRoot()[0].Name} – {AppName}";
        ShowFolderStatus();
    }

    /// <summary>Closes the open archive and those around it.</summary>
    private void CloseCurrent()
    {
        StopInspecting();
        if (_archive is { } archive)
        {
            if (HasOuter || IsCopyOrLink)
            {
                CloseTemporary(archive);
            }
            else
            {
                archive.Dispose();
            }
        }

        CloseOuter();
        _archive = null;
        _memoryAllowedFor = null;
    }

    private void ShowFolderStatus()
    {
        ArchiveNode folder = CurrentFolder!;
        Status = $"{CountItems(_listed.Count)}, {ArchiveNode.FormatSize(folder.Size ?? 0)}";
    }

    private ArchiveEntry[] SelectedEntries(SevenZipArchive archive) => SelectedItems.Count == 0
        ? [.. archive.Entries]
        : [.. SelectedItems.SelectMany(n => n.CollectEntries())];

    private string SuggestDestination()
    {
        // The copy of a nested or decrypted archive is in a temporary folder, so go by where the outermost one is.
        string outermost = OutermostPath ?? Path.Combine(Start.DownloadsFolder, NameOf(Outermost!));
        string archivePath = Path.Combine(Path.GetDirectoryName(outermost)!, Path.GetFileName(_archive!.FilePath));

        // Without an extension the folder would have the archive's own name.
        string path = Path.Combine(Path.GetDirectoryName(archivePath)!, WithoutExtensions(archivePath));
        return path == (IsCopyOrLink ? outermost : archivePath) ? Tr.Get("common.phrases.extractedFolder", path) : path;
    }

    /// <summary>File name of an archive without its extensions: "a" for a.7z, a.7z.001 and a.tar.gz.</summary>
    private static string WithoutExtensions(string archive)
    {
        string name = Path.GetFileNameWithoutExtension(archive);
        if (SplitFile.WholePath(archive) is not null && DiskItem.HasArchiveExtension(name))
        {
            name = Path.GetFileNameWithoutExtension(name);
        }

        return name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    private static string CountItems(int count) => Tr.Count("common.count.items", count);

    private static string CountFiles(int count) => Tr.Count("common.count.files", count);

    private static string CountArchives(int count) => Tr.Count("common.count.archives", count);

    /// <param name="gate">Closed while the user holds the work.</param>
    /// <param name="isGentle">Tells whether to rest now and then.</param>
    /// <param name="cancellationToken">Ends the waiting.</param>
    private sealed class LatestProgress(ManualResetEventSlim gate, Func<bool> isGentle, CancellationToken cancellationToken) : IProgress<OperationProgress>
    {
        // Of each of these periods, gentle work rests in the second half. All threads rest together, so the processor is free then.
        private const int Period = 200;

        private readonly Lock _lock = new();
        private OperationProgress _value;

        public OperationProgress Value
        {
            get { lock (_lock) { return _value; } }
        }

        public void Report(OperationProgress value)
        {
            lock (_lock) { _value = value; }

            // The engine reports from the threads that do the work, so keeping them here holds it.
            try
            {
                gate.Wait(cancellationToken);
                if (isGentle() && (int)(Environment.TickCount64 % Period) is >= Period / 2 and var passed)
                {
                    cancellationToken.WaitHandle.WaitOne(Period - passed);
                }
            }
            catch (OperationCanceledException)
            {
                // Whoever does the work finds out on its own.
            }
        }
    }
}