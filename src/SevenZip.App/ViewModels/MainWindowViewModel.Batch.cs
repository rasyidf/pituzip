using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.ViewModels;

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
            await RunBatchAsync(paths, password: null, "Tested", ", no problems found", async () =>
            {
                SevenZipArchive archive = _archive!;
                return await ProcessAsync(archive, [.. archive.Entries], "Testing", "Tested", string.Empty, archive.Test);
            });
        }
    }

    /// <summary>Says where <see cref="ExtractToFolderCommand"/> puts the files.</summary>
    public string ExtractToFolderLabel => SelectedArchives() switch
    {
        // An underscore would mark the next letter as a shortcut key.
        [var path] => $"Extract to “{FolderNameFor(path).Replace("_", "__")}”",
        _ => "Extract to separate folders",
    };

    /// <summary>Extracts the selected archives straight into the folder they are in. Asks before it replaces a file.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExtractBesideAsync() => ExtractWithoutDialogAsync(ownFolder: false);

    /// <summary>Extracts each selected archive to a folder with its name, next to it. Asks before it replaces a file.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExtractToFolderAsync() => ExtractWithoutDialogAsync(ownFolder: true);

    private async Task ExtractWithoutDialogAsync(bool ownFolder)
    {
        IReadOnlyList<string> paths = SelectedArchives();
        if (paths.Count == 0)
        {
            return;
        }

        var questions = new OverwriteQuestions(_dialogs);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string target = string.Empty;
        string suffix = !ownFolder ? " here" : paths is [var only] ? $" to {FolderNameFor(only)}" : " to separate folders";
        bool completed = await RunBatchAsync(paths, password: null, "Extracted", suffix, () =>
        {
            string archive = OutermostPath!;
            string folder = Path.GetDirectoryName(archive)!;
            target = ownFolder ? Unused(Path.Combine(folder, FolderNameFor(archive)), folders) : folder;
            var request = new ExtractRequest(target, OverwriteMode.Ask) { AvoidDuplicateRoot = ownFolder && Settings.AvoidDuplicateRoot };
            return ExtractToAsync([.. _archive!.Entries], request, questions);
        });
        if (completed && ownFolder && paths.Count == 1 && Directory.Exists(target))
        {
            await Start.ShowFileAsync(target);
        }
    }

    /// <summary>Name of the folder for the content of an archive on disk.</summary>
    private string FolderNameFor(string path)
    {
        string file = Path.GetFileName(path);
        string? encryption = _encryptionExtensions.FirstOrDefault(e => file.EndsWith("." + e, StringComparison.OrdinalIgnoreCase));
        string name = WithoutExtensions(encryption is null ? file : file[..^(encryption.Length + 1)]);

        // Without an extension the folder would have the archive's own name.
        return name == file ? name + " extracted" : name;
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
            $"{Count(paths.Count, "archive")}, each in its own folder,", needsPassword: true) is not { } request)
        {
            return;
        }

        var questions = new OverwriteQuestions(_dialogs);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Settings.LastExtractFolder = request.Destination;
        bool completed = await RunBatchAsync(paths, request.Password, "Extracted", $" to {request.Destination}", () =>
        {
            string folder = Unused(Path.Combine(request.Destination, Path.GetFileName(SuggestDestination())), folders);
            return ExtractToAsync([.. _archive!.Entries], request with { Destination = folder }, questions);
        });
        if (completed && request.OpenFolder)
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
    /// <param name="pastVerb">What was done, for the result.</param>
    /// <param name="successSuffix">Added to the result if there were no problems.</param>
    /// <param name="work">Works on the open archive. Returns false if it was stopped.</param>
    private async Task<bool> RunBatchAsync(IReadOnlyList<string> paths, string? password, string pastVerb, string successSuffix, Func<Task<bool>> work)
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
                batch.Prefix = paths.Count == 1 ? string.Empty : $"{++started} of {paths.Count}: ";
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
                    batch.Add("damaged, some items may be missing");
                }
                else if (!finished && batch.Problems.Count == problems)
                {
                    batch.Add("skipped, because it needs a password");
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
        string result = succeeded == paths.Count ? $"{pastVerb} {Count(succeeded, "archive")}{successSuffix}"
            : $"{pastVerb} {succeeded} of {Count(paths.Count, "archive")} without problems";
        Status = batch.IsCancelled ? $"Cancelled. {result}" : result;
        if (batch.Problems.Count > 0)
        {
            await _dialogs.ShowMessageAsync($"{pastVerb} with problems", $"{result}. Problems:", batch.Problems);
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