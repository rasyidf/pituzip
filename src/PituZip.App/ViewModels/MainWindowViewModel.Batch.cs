using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Links;

namespace PituZip.App.ViewModels;

// Extracting and testing several archives in one go.
public sealed partial class MainWindowViewModel
{
    // Set while several archives are processed. Each is opened like a single one, but not shown.
    private Batch? _batch;

    /// <summary>Opens a file that was given to the app. Several archives are extracted instead, as only one can be shown.</summary>
    /// <param name="paths">Full paths.</param>
    public async Task OpenPathsAsync(IReadOnlyList<string> paths)
    {
        if (IsBusy || _disposed || _batch is not null)
        {
            return;
        }

        if (paths is [var link] && LinkSource.IsLink(link))
        {
            await OpenLinkAsync(link);
            return;
        }

        paths = WithoutLaterParts(paths);
        if (paths is not [var path])
        {
            await ExtractManyAsync(paths);
        }
        else if (ChecksumFile.HasUsualName(path))
        {
            await CheckAsync(path);
        }
        else
        {
            await OpenPathAsync(path);
        }
    }

    /// <summary>True if <see cref="OpenPathsAsync"/> makes sense for files: any single one, or several archives.</summary>
    /// <param name="paths">Full paths.</param>
    public bool CanOpen(IReadOnlyList<string> paths) => paths.Count > 0 && !paths.Any(Directory.Exists)
        && (WithoutLaterParts(paths) is var archives) && (archives.Count == 1 || archives.All(a => DiskItem.HasArchiveExtension(a, _encryptionExtensions)));

    /// <summary>Extracts the archives that are selected in the file browser.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ExtractSelectedAsync()
    {
        IReadOnlyList<string> paths = SelectedArchives();
        if (paths is not [var path])
        {
            await ExtractManyAsync(paths);
            return;
        }

        await OpenPathAsync(path);
        if (OutermostPath == path && ExtractCommand.CanExecute(null))
        {
            await ExtractCommand.ExecuteAsync(null);
        }
    }

    /// <summary>Tests the archives that are selected in the file browser.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task TestSelectedAsync()
    {
        if (SelectedArchives() is { Count: > 0 } paths)
        {
            await RunBatchAsync(paths, password: null,
                n => Tr.Get("status.done.tested", n), n => Tr.Get("status.done.testedOk", n), async () =>
            {
                SevenZipArchive archive = _archive!;
                return await ProcessAsync(archive, [.. archive.Entries], n => Tr.Get("status.busy.testing", n), n => Tr.Get("status.done.tested", n), archive.Test);
            });
        }
    }

    /// <summary>Says where <see cref="ExtractToFolderCommand"/> puts the files.</summary>
    public string ExtractToFolderLabel => SelectedArchives() switch
    {
        // An underscore would mark the next letter as a shortcut key.
        [var path] => Tr.Get("pages.explorer.menu.extractToNamed", FolderNameFor(path).Replace("_", "__")),
        _ => Tr.Get("pages.explorer.menu.extractToSeparate"),
    };

    /// <summary>Extracts the selected archives straight into the folder they are in. Asks before it replaces a file.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExtractBesideAsync() => ExtractWithoutDialogAsync(SelectedArchives(), ownFolder: false);

    /// <summary>Extracts each selected archive to a folder with its name, next to it. Asks before it replaces a file.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExtractToFolderAsync() => ExtractWithoutDialogAsync(SelectedArchives(), ownFolder: true);

    /// <summary>Does what the app was started for.</summary>
    public async Task RunAsync(StartRequest request)
    {
        if (request.Action != StartAction.Open && request.Paths.FirstOrDefault(p => !Path.Exists(p)) is { } missing)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("errors.title"), Tr.Get("errors.open.missing", missing));
            return;
        }

        switch (request.Action)
        {
            case StartAction.Compress:
                await CompressAsync(request.Paths);
                break;
            case StartAction.ExtractHere or StartAction.ExtractToFolder:
                ShowExplorerCommand.Execute(null);
                await Start.NavigateAsync(Path.GetDirectoryName(request.Paths[0])!);
                await ExtractWithoutDialogAsync(request.Paths, request.Action == StartAction.ExtractToFolder);
                break;
            default:
                await OpenPathsAsync(request.Paths);
                break;
        }
    }

    private async Task ExtractWithoutDialogAsync(IReadOnlyList<string> paths, bool ownFolder)
    {
        if (paths.Count == 0)
        {
            return;
        }

        var questions = new OverwriteQuestions(_dialogs);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string target = string.Empty;
        Func<string, string> success = !ownFolder ? n => Tr.Get("status.done.extractedHere", n)
            : paths is [var only] ? n => Tr.Get("status.done.extractedTo", n, FolderNameFor(only))
            : n => Tr.Get("status.done.extractedToSeparate", n);
        var whole = new List<string>();
        bool completed = await RunBatchAsync(paths, password: null, n => Tr.Get("status.done.extracted", n), success, () =>
        {
            string archive = OutermostPath!;
            string folder = Path.GetDirectoryName(archive)!;
            target = ownFolder ? Unused(Path.Combine(folder, FolderNameFor(archive)), folders) : folder;
            var request = new ExtractRequest(target, OverwriteMode.Ask) { AvoidDuplicateRoot = ownFolder && Settings.AvoidDuplicateRoot };
            return ExtractAllAsync(request, questions, whole);
        });
        if (!completed || _disposed)
        {
            return;
        }

        await TrashArchivesAsync(Settings.TrashArchives, whole, paths);
        if (ownFolder && paths.Count == 1 && Directory.Exists(target))
        {
            await Start.ShowFileAsync(target);
        }

        // Several folders are all in the one that the archives are in.
        if (Settings.OpenAfterExtract && !_disposed && (paths.Count == 1 ? target : Path.GetDirectoryName(paths[0])!) is var shown && Directory.Exists(shown))
        {
            await _dialogs.OpenFolderAsync(shown);
        }
    }

    /// <summary>Extracts everything from the open archive of a batch, and remembers its files if nothing is missing.</summary>
    /// <param name="request">The choices.</param>
    /// <param name="questions">Asks about existing files.</param>
    /// <param name="whole">Gets the files of the archive.</param>
    /// <returns>False if it was stopped.</returns>
    private async Task<bool> ExtractAllAsync(ExtractRequest request, OverwriteQuestions questions, List<string> whole)
    {
        Extraction outcome = await ExtractToAsync([.. _archive!.Entries], request, questions);
        if (outcome == Extraction.Complete && WholeFilesOnDisk() is { } files)
        {
            whole.AddRange(files);
        }

        return outcome != Extraction.Stopped;
    }

    /// <summary>Moves the archives of a batch to the trash if the user wants that. Asks once for all of them.</summary>
    /// <param name="mode">What the user wants.</param>
    /// <param name="whole">Files of the archives from which nothing is missing.</param>
    /// <param name="paths">All archives.</param>
    private async Task TrashArchivesAsync(TrashMode mode, List<string> whole, IReadOnlyList<string> paths)
    {
        int count = paths.Count(whole.Contains);
        if (mode != TrashMode.Never && count > 0 && !_disposed
            && await MayTrashAsync(mode, count == 1 ? Path.GetFileName(paths.First(whole.Contains)) : CountArchives(count)))
        {
            await MoveArchivesToTrashAsync([.. whole.Distinct()]);
            await Start.RefreshAsync();
        }

        // Problems were listed already, but not why the archive is still there.
        if (mode == TrashMode.Always && count < paths.Count && !_disposed)
        {
            Status = Tr.Get("status.archiveKept", Status);
        }
    }

    /// <summary>Name of the folder for the content of an archive on disk.</summary>
    private string FolderNameFor(string path)
    {
        string file = Path.GetFileName(path);
        string? encryption = _encryptionExtensions.FirstOrDefault(e => file.EndsWith("." + e, StringComparison.OrdinalIgnoreCase));
        string name = WithoutExtensions(encryption is null ? file : file[..^(encryption.Length + 1)]);

        // Without an extension the folder would have the archive's own name.
        return name == file ? Tr.Get("common.phrases.extractedFolder", name) : name;
    }

    /// <summary>Returns the path, or one with a number if it was used before: a.zip and a.7z would otherwise be mixed.</summary>
    private static string Unused(string path, HashSet<string> used)
    {
        string result = path;
        for (int i = 2; !used.Add(result); i++)
        {
            result = $"{path} ({i})";
        }

        return result;
    }

    private async Task ExtractManyAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        string suggested = Settings.ExtractTo == ExtractTarget.LastUsed && Directory.Exists(Settings.LastExtractFolder)
            ? Settings.LastExtractFolder : Path.GetDirectoryName(paths[0])!;
        if (await _dialogs.AskExtractAsync(suggested,
            Tr.Get("dialogs.extract.titleSeveral", CountArchives(paths.Count)), needsPassword: true) is not { } request)
        {
            return;
        }

        var questions = new OverwriteQuestions(_dialogs);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var whole = new List<string>();
        Settings.LastExtractFolder = request.Destination;
        bool completed = await RunBatchAsync(paths, request.Password, n => Tr.Get("status.done.extracted", n),
            n => Tr.Get("status.done.extractedTo", n, request.Destination), () =>
        {
            string folder = Unused(Path.Combine(request.Destination, Path.GetFileName(SuggestDestination())), folders);
            return ExtractAllAsync(request with { Destination = folder }, questions, whole);
        });
        if (!completed || _disposed)
        {
            return;
        }

        await TrashArchivesAsync(request.TrashArchive, whole, paths);
        if (request.OpenFolder && !_disposed)
        {
            await _dialogs.OpenFolderAsync(request.Destination);
        }
    }

    /// <summary>
    /// Opens archives one after the other and works on each. Problems are shown together at the end, so that one bad archive
    /// does not hold up the others. Returns false if the user stopped it.
    /// </summary>
    /// <param name="paths">The archives.</param>
    /// <param name="password">Tried on all of them, if there is one. Each that needs another one asks for it.</param>
    /// <param name="done">Says what was done, for a number of archives.</param>
    /// <param name="success">Says it if there were no problems.</param>
    /// <param name="work">Works on the open archive. Returns false if it was stopped.</param>
    private async Task<bool> RunBatchAsync(IReadOnlyList<string> paths, string? password, Func<string, string> done, Func<string, string> success,
        Func<Task<bool>> work)
    {
        var batch = new Batch();
        int succeeded = 0;
        int started = 0;
        _batch = batch;
        try
        {
            foreach (string path in paths)
            {
                CloseArchive();
                int problems = batch.Problems.Count;
                batch.Name = Path.GetFileName(path);
                batch.Prefix = paths.Count == 1 ? string.Empty : Tr.Get("status.busy.step", ++started, paths.Count);
                await OpenPathAsync(path, password, folder: string.Empty);
                bool finished = _archive is not null && !batch.IsCancelled && await work();
                if (_disposed)
                {
                    return false;
                }

                if (batch.IsCancelled)
                {
                    break;
                }

                if (_archive is { HasErrors: true })
                {
                    batch.Add(Tr.Get("errors.batch.damaged"));
                }
                else if (!finished && batch.Problems.Count == problems)
                {
                    batch.Add(Tr.Get("errors.batch.needsPassword"));
                }

                succeeded += batch.Problems.Count == problems ? 1 : 0;
            }
        }
        finally
        {
            _batch = null;
            if (!_disposed)
            {
                CloseArchive();
            }
        }

        await Start.RefreshAsync();
        string result = succeeded == paths.Count ? success(CountArchives(succeeded))
            : done(Tr.Get("status.done.partly", succeeded, CountArchives(paths.Count)));
        Status = batch.IsCancelled ? Tr.Get("status.cancelledWith", result) : result;
        if (batch.Problems.Count > 0)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("status.finishedWithProblems"), Tr.Get("status.problemsFollow", result), batch.Problems);
        }

        return !batch.IsCancelled;
    }

    /// <summary>Shows a problem, or keeps it for the end while several archives are processed.</summary>
    private Task ReportAsync(string title, string message, IReadOnlyList<string>? details = null)
    {
        if (_batch is null)
        {
            return _dialogs.ShowMessageAsync(title, message, details);
        }

        foreach (string problem in details ?? [message])
        {
            _batch.Add(problem);
        }

        return Task.CompletedTask;
    }

    private IReadOnlyList<string> SelectedArchives() => WithoutLaterParts([.. Start.SelectedItems.Where(i => !i.IsDirectory).Select(i => i.Path)]);

    /// <summary>Replaces the parts of split archives by the first one, as that opens all of them.</summary>
    private static IReadOnlyList<string> WithoutLaterParts(IReadOnlyList<string> paths) => [.. paths.Select(SevenZipArchive.FindFirstPart).Distinct()];

    /// <summary>What is known while several archives are processed.</summary>
    private sealed class Batch
    {
        /// <summary>Everything that went wrong, with the names of the archives.</summary>
        public List<string> Problems { get; } = [];

        /// <summary>File name of the current archive.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Comes before the status, to show how far this is.</summary>
        public string Prefix { get; set; } = string.Empty;

        /// <summary>True after the user stopped it.</summary>
        public bool IsCancelled { get; set; }

        public void Add(string problem) => Problems.Add($"{Name}: {problem}");
    }
}