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