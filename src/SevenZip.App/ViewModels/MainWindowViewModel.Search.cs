using System.IO.Enumeration;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;

namespace SevenZip.App.ViewModels;

// Finding items by name, and checksums.
public sealed partial class MainWindowViewModel
{
    private IReadOnlyList<ArchiveNode>? _found;

    /// <summary>
    /// Part of a name to look for in the current folder and below. With * or ? it is a pattern for the whole name.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching), nameof(Items), nameof(IsFolderEmpty), nameof(EmptyText))]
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

    /// <summary>Shows the SHA-256 checksum of the open archive or the selected file, to compare with a published one.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ChecksumAsync()
    {
        if ((OutermostPath ?? (Start.SelectedItems is [{ IsDirectory: false } item] ? item.Path : null)) is not { } path)
        {
            await _dialogs.ShowMessageAsync("SHA-256 checksum", "Select one file first.");
            return;
        }

        string previousStatus = Status;
        string name = Path.GetFileName(path);
        string? checksum = null;
        bool completed = await RunAsync($"Reading {name}…", (progress, token) => checksum = Checksum.Sha256(path, progress, token));
        if (!completed || _disposed)
        {
            return;
        }

        Status = previousStatus;
        if (await _dialogs.ConfirmAsync("SHA-256 checksum", $"{name}\n\n{checksum}", "Copy"))
        {
            await _dialogs.CopyTextAsync(checksum!);
        }
    }
}