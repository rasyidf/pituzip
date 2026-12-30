using System.IO.Enumeration;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.ViewModels;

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

    /// <summary>True while the list shows search results.</summary>
    public bool IsSearching => _found is not null;

    /// <summary>Shown in place of an empty list.</summary>
    public string EmptyText => IsSearching ? "Nothing found" : "This folder is empty";

    // Runs before the change is announced, so Items is up to date by then.
    partial void OnSearchTextChanged(string value)
    {
        string text = value.Trim();
        SelectedItems = [];
        _found = text.Length == 0 || CurrentFolder is null ? null : Find(CurrentFolder, text);
        if (_found is not null)
        {
            Status = $"{Count(_found.Count, "item")} found in {CurrentFolder!.Name}";
        }
        else if (CurrentFolder is not null)
        {
            ShowFolderStatus();
        }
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
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ChecksumAsync(ChecksumAlgorithm? algorithm) => ShowChecksumsAsync([algorithm ?? Extensions.Checksums.Single(c => c.Id == "sha256")]);

    /// <summary>Shows the checksums of all algorithms.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task AllChecksumsAsync() => ShowChecksumsAsync(Extensions.Checksums);

    private async Task ShowChecksumsAsync(IReadOnlyList<ChecksumAlgorithm> algorithms)
    {
        string title = algorithms is [var only] ? $"{only.Name} checksum" : "Checksums";
        if ((OutermostPath ?? (Start.SelectedItems is [{ IsDirectory: false } item] ? item.Path : null)) is not { } path)
        {
            await _dialogs.ShowMessageAsync(title, "Select one file first.");
            return;
        }

        string previousStatus = Status;
        string name = Path.GetFileName(path);
        IReadOnlyList<string> values = [];
        bool completed = await RunAsync($"Reading {name}…", (progress, token) =>
            values = Guard(title, () => Checksum.Compute(path, algorithms, progress, token)));
        if (!completed || _disposed)
        {
            return;
        }

        Status = previousStatus;
        string text = values is [var value] ? value : string.Join(Environment.NewLine, algorithms.Zip(values, (a, v) => $"{a.Name}: {v}"));
        if (await _dialogs.ConfirmAsync(title, $"{name}\n\n{text}", "Copy"))
        {
            await _dialogs.CopyTextAsync(text);
        }
    }

    /// <summary>Writes the SHA-256 checksums of the open archive or the selected files to a file next to them.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CreateChecksumFileAsync()
    {
        const string title = "Create checksum file";
        string[] files = OutermostPath is { } archive
            ? [.. SplitFile.WholePath(archive) is { } whole ? SplitFile.FindParts(whole) : [archive]]
            : [.. Start.SelectedItems.Where(i => !i.IsDirectory).Select(i => i.Path)];
        if (files.Length == 0)
        {
            await _dialogs.ShowMessageAsync(title, "Select one or more files first.");
            return;
        }

        string folder = Path.GetDirectoryName(files[0])!;
        string name = files.Length == 1 ? Path.GetFileName(files[0])
            : OutermostPath is { } first ? Path.GetFileNameWithoutExtension(first)
            : Path.GetFileName(folder) is { Length: > 0 } last ? last : "checksums";
        string target = Path.Combine(folder, name + ChecksumFile.Extension);
        files = [.. files.Where(f => f != target)];
        if (File.Exists(target)
            && !await _dialogs.ConfirmAsync(title, $"{Path.GetFileName(target)} already exists. Replace it?", "Replace"))
        {
            return;
        }

        ChecksumAlgorithm sha256 = Extensions.Checksums.Single(c => c.Id == "sha256");
        if (await RunAsync($"Reading {Count(files.Length, "file")}…", (progress, token) => ChecksumFile.Create(target, files, sha256, progress, token))
            && !_disposed)
        {
            await Start.RefreshAsync();
            Status = $"Created {Path.GetFileName(target)} for {Count(files.Length, "file")}";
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
        const string title = "Check files";
        string previousStatus = Status;
        IReadOnlyList<ChecksumResult> results = [];
        if (!await RunAsync("Checking files…", (progress, token) =>
                results = Guard(title, () => ChecksumFile.Check(list, ChecksumFile.Read(list), Extensions.Checksums, progress, token)))
            || _disposed)
        {
            return;
        }

        Status = previousStatus;
        string name = Path.GetFileName(list);
        string[] problems = [.. results.Where(r => r.State != ChecksumState.Match).Select(r => $"{r.Name}: {Describe(r.State)}")];
        await _dialogs.ShowMessageAsync(title, results.Count == 0 ? $"{name} has no checksums that this app can read."
            : problems.Length > 0 ? $"{results.Count - problems.Length} of {Count(results.Count, "file")} match {name}. Problems:"
            : results.Count == 1 ? $"{results[0].Name} matches {name}."
            : $"All {results.Count} files match {name}.", problems);
    }

    private static string Describe(ChecksumState state) => state switch
    {
        ChecksumState.Different => "different content, so it was changed or is damaged",
        ChecksumState.Missing => "not found",
        ChecksumState.Outside => "in another folder, not checked",
        ChecksumState.UnknownAlgorithm => "unknown kind of checksum, not checked",
        _ => "could not be read",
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