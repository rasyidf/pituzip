using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;

namespace SevenZip.App.ViewModels;

// The details sidebar, view settings and small helpers for the menus.
public sealed partial class MainWindowViewModel
{
    /// <summary>What the details sidebar shows: the selection, or the open archive or folder.</summary>
    [ObservableProperty]
    public partial ItemDetails Details { get; private set; }

    partial void OnSelectedItemsChanged(IReadOnlyList<ArchiveNode> value) => UpdateDetails();

    partial void OnCurrentFolderChanged(ArchiveNode? value) => UpdateDetails();

    [RelayCommand]
    private void ToggleDetails() => Settings.ShowDetails = !Settings.ShowDetails;

    [RelayCommand]
    private void ToggleHidden() => Settings.ShowHidden = !Settings.ShowHidden;

    [RelayCommand]
    private void SetTheme(AppTheme theme) => Settings.Theme = theme;

    /// <summary>Shows the open archive, the selected file or the current folder in the system's file manager.</summary>
    [RelayCommand]
    private Task RevealAsync() => OutermostPath is { } archive
        ? _dialogs.RevealAsync(archive)
        : _dialogs.RevealAsync(Start.SelectedItems is [var item, ..] ? item.Path : Start.CurrentPath);

    /// <summary>Copies the paths of the selected items, one per line; without a selection, that of the archive or folder.</summary>
    [RelayCommand]
    private Task CopyPathAsync()
    {
        IEnumerable<string> paths = _archive is null ? Start.SelectedItems.Select(i => i.Path) : SelectedItems.Select(n => n.FullPath);
        string text = string.Join(Environment.NewLine, paths);
        return _dialogs.CopyTextAsync(text.Length > 0 ? text : OutermostPath ?? Start.CurrentPath);
    }

    private void UpdateDetails() => Details = CreateDetails();

    private ItemDetails CreateDetails() => _archive is { } archive && CurrentFolder is not null
        ? ItemDetails.Of(archive, CurrentFolder.PathFromRoot()[0], SelectedItems, IsNested ? OutermostPath : null)
        : ItemDetails.Of(Start.CurrentPath, Start.Items, Start.SelectedItems);
}