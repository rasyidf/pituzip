using System.IO.Enumeration;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

// Finding items by name, and checksums.
public sealed partial class MainWindowViewModel
{
    private IReadOnlyList<ArchiveNode>? _found;

    /// <summary>
    /// Part of a name to look for in the current folder and below. With * or ? it is a pattern for the whole name.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching), nameof(Items), nameof(IsFolderEmpty), nameof(EmptyText), nameof(ShowsSeveralFolders))]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>True to look for the text in the files instead of in their names. That starts with Enter, as it has to unpack them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchHint))]
    public partial bool SearchesInFiles { get; set; }

    /// <summary>True if capital and small letters are different when looking in files.</summary>
    [ObservableProperty]
    public partial bool MatchesCase { get; set; }

    /// <summary>Shown in the empty search box.</summary>
    public string SearchHint => SearchesInFiles ? Tr.Get("pages.explorer.search.inFilesHint") : Tr.Get("pages.explorer.search.placeholder");

    /// <summary>True while the list shows search results.</summary>
    public bool IsSearching => _found is not null;

    /// <summary>Shown in place of an empty list.</summary>
    public string EmptyText => IsSearching ? Tr.Get("pages.explorer.empty.search") : Tr.Get("pages.explorer.empty.folder");

    // Runs before the change is announced, so Items is up to date by then.
    partial void OnSearchTextChanged(string value)
    {
        string text = value.Trim();
        SelectedItems = [];
        if (SearchesInFiles && text.Length > 0)
        {
            // What is listed stays until the new search is started.
            return;
        }

        _found = text.Length == 0 || CurrentFolder is null ? null : Find(CurrentFolder, text);
        if (_found is not null)
        {
            Status = Tr.Get("status.found", CountItems(_found.Count), CurrentFolder!.Name);
        }
        else if (CurrentFolder is not null)
        {
            ShowFolderStatus();
        }
    }

    partial void OnSearchesInFilesChanged(bool value)
    {
        if (!value)
        {
            OnSearchTextChanged(SearchText);
        }
        else if (_found is not null)
        {
            _found = null;
            SelectedItems = [];
            ShowFolderStatus();
        }

        NotifyFound();
    }

    private void NotifyFound()
    {
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(Items));
        OnPropertyChanged(nameof(IsFolderEmpty));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(ShowsSeveralFolders));
    }

    /// <summary>Looks for the text in all files of the current folder and below, and lists those that have it.</summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnArchive))]
    private async Task SearchInFilesAsync()
    {
        // Spaces can be part of what is looked for.
        string text = SearchText;
        if (!SearchesInFiles || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        SevenZipArchive archive = _archive!;
        ArchiveNode folder = CurrentFolder!;
        bool matchCase = MatchesCase;
        List<ArchiveNode> files = [.. folder.SelfAndDescendants().Where(n => n.Entry is { IsDirectory: false, IsLink: false })];
        var found = new HashSet<ArchiveEntry>(ReferenceEqualityComparer.Instance);
        int notText = 0;

        // With a wrong password, only the files that need another one are searched again.
        if (files.Count > 0 && !await ProcessAsync(archive, [.. files.Select(n => n.Entry!)], n => Tr.Get("status.busy.searching", n),
            n => Tr.Get("status.done.searched", n), (batch, progress, token) =>
            {
                TextSearchResult result = TextSearch.Run(archive, batch, text, matchCase, progress, token);
                found.UnionWith(result.Found);
                notText += result.NotText;
                return result.Summary;
            }))
        {
            return;
        }

        if (_disposed || CurrentFolder != folder)
        {
            return;
        }

        files.RemoveAll(n => !found.Contains(n.Entry!));
        files.Sort(ArchiveNode.Compare);
        SelectedItems = [];
        _found = files;
        NotifyFound();
        string status = Tr.Get("status.found", CountItems(files.Count), folder.Name);
        Status = notText == 0 ? status : Tr.Get("status.foundNotText", status, CountFiles(notText));
    }

    private static List<ArchiveNode> Find(ArchiveNode folder, string text)
    {
        bool isPattern = text.AsSpan().ContainsAny('*', '?');
        List<ArchiveNode> found = [.. folder.SelfAndDescendants().Where(n => n != folder && (isPattern
            ? FileSystemName.MatchesSimpleExpression(text, n.Name)
            : n.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)))];
        found.Sort(ArchiveNode.Compare);
        return found;
    }

    /// <summary>Shows checksums of the open archive or the selected file, to compare with published ones.</summary>
    /// <param name="algorithm">The algorithm, or null for SHA-256.</param>
    [RelayCommand(CanExecute = nameof(CanReadFile))]
    private Task ChecksumAsync(ChecksumAlgorithm? algorithm) => ShowChecksumsAsync([algorithm ?? Extensions.Checksums.Single(c => c.Id == "sha256")]);

    /// <summary>Shows the checksums of all algorithms.</summary>
    [RelayCommand(CanExecute = nameof(CanReadFile))]
    private Task AllChecksumsAsync() => ShowChecksumsAsync(Extensions.Checksums);

    private async Task ShowChecksumsAsync(IReadOnlyList<ChecksumAlgorithm> algorithms)
    {
        string title = algorithms is [var only] ? Tr.Get("dialogs.checksum.titleOne", only.Name) : Tr.Get("dialogs.checksum.titleAll");
        if ((OutermostPath ?? (Start.SelectedItems is [{ IsDirectory: false } item] ? item.Path : null)) is not { } path)
        {
            await _dialogs.ShowMessageAsync(title, Tr.Get("dialogs.checksum.selectOne"));
            return;
        }

        string previousStatus = Status;
        string name = Path.GetFileName(path);
        IReadOnlyList<string> values = [];
        bool completed = await RunAsync(Tr.Get("status.busy.reading", name), (progress, token) =>
            values = Guard(title, () => Checksum.Compute(path, algorithms, progress, token)));
        if (!completed || _disposed)
        {
            return;
        }

        Status = previousStatus;
        string text = values is [var value] ? value : string.Join(Environment.NewLine, algorithms.Zip(values, (a, v) => $"{a.Name}: {v}"));
        if (await _dialogs.ConfirmAsync(title, $"{name}\n\n{text}", Tr.Get("common.actions.copy")))
        {
            await _dialogs.CopyTextAsync(text);
        }
    }

    /// <summary>Writes the SHA-256 checksums of the open archive or the selected files to a file next to them.</summary>
    [RelayCommand(CanExecute = nameof(CanReadFile))]
    private async Task CreateChecksumFileAsync()
    {
        string title = Tr.Get("dialogs.checksum.create.title");
        string[] files = OutermostPath is { } archive
            ? [.. SplitFile.WholePath(archive) is { } whole ? SplitFile.FindParts(whole) : [archive]]
            : [.. Start.SelectedItems.Where(i => !i.IsDirectory).Select(i => i.Path)];
        if (files.Length == 0)
        {
            await _dialogs.ShowMessageAsync(title, Tr.Get("dialogs.checksum.create.selectSome"));
            return;
        }

        string folder = Path.GetDirectoryName(files[0])!;
        string name = files.Length == 1 ? Path.GetFileName(files[0])
            : OutermostPath is { } first ? Path.GetFileNameWithoutExtension(first)
            : Path.GetFileName(folder) is { Length: > 0 } last ? last : "checksums";
        string target = Path.Combine(folder, name + ChecksumFile.Extension);
        files = [.. files.Where(f => f != target)];
        if (File.Exists(target)
            && !await _dialogs.ConfirmAsync(title, Tr.Get("dialogs.replace.message", Path.GetFileName(target)), Tr.Get("common.actions.replace")))
        {
            return;
        }

        ChecksumAlgorithm sha256 = Extensions.Checksums.Single(c => c.Id == "sha256");
        if (await RunAsync(Tr.Get("status.busy.reading", CountFiles(files.Length)), (progress, token) => ChecksumFile.Create(target, files, sha256, progress, token))
            && !_disposed)
        {
            await Start.RefreshAsync();
            Status = Tr.Get("status.done.checksumsCreated", Path.GetFileName(target), CountFiles(files.Length));
        }
    }

    /// <summary>Compares files with a list of checksums: the selected one, that of the open archive, or one the user picks.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CheckChecksumFileAsync()
    {
        string? list = OutermostPath is { } archive
            ? File.Exists(archive + ChecksumFile.Extension) ? archive + ChecksumFile.Extension : null
            : Start.SelectedItems is [{ IsDirectory: false } item] && ChecksumFile.HasUsualName(item.Path) ? item.Path : null;
        list ??= (await _dialogs.PickFilesAsync()).FirstOrDefault();
        if (list is not null)
        {
            await CheckAsync(list);
        }
    }

    private async Task CheckAsync(string list)
    {
        string title = Tr.Get("dialogs.checksum.check.title");
        string previousStatus = Status;
        IReadOnlyList<ChecksumResult> results = [];
        if (!await RunAsync(Tr.Get("status.busy.checking"), (progress, token) =>
                results = Guard(title, () => ChecksumFile.Check(list, ChecksumFile.Read(list), Extensions.Checksums, progress, token)))
            || _disposed)
        {
            return;
        }

        Status = previousStatus;
        string name = Path.GetFileName(list);
        string[] problems = [.. results.Where(r => r.State != ChecksumState.Match).Select(r => $"{r.Name}: {Describe(r.State)}")];
        await _dialogs.ShowMessageAsync(title, results.Count == 0 ? Tr.Get("dialogs.checksum.check.nothing", name)
            : problems.Length > 0 ? Tr.Get("dialogs.checksum.check.someMatch", results.Count - problems.Length, CountFiles(results.Count), name)
            : results.Count == 1 ? Tr.Get("dialogs.checksum.check.oneMatches", results[0].Name, name)
            : Tr.Get("dialogs.checksum.check.allMatch", results.Count, name), problems);
    }

    private static string Describe(ChecksumState state) => state switch
    {
        ChecksumState.Different => Tr.Get("dialogs.checksum.results.different"),
        ChecksumState.Missing => Tr.Get("dialogs.checksum.results.missing"),
        ChecksumState.Outside => Tr.Get("dialogs.checksum.results.outside"),
        ChecksumState.UnknownAlgorithm => Tr.Get("dialogs.checksum.results.unknown"),
        _ => Tr.Get("errors.items.readFailed"),
    };

    /// <summary>Runs code that may come from a plugin, and turns errors nobody expects into ones the app reports.</summary>
    private static T Guard<T>(string name, Func<T> work)
    {
        try
        {
            return work();
        }
        catch (Exception e) when (e is not (OperationCanceledException or SevenZipException or IOException or UnauthorizedAccessException))
        {
            throw new SevenZipException($"{name}: {(e is AggregateException { InnerException: { } inner } ? inner : e).Message}");
        }
    }
}