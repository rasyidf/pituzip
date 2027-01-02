using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

// The details sidebar, view settings and small helpers for the menus.
public sealed partial class MainWindowViewModel
{
    private IReadOnlyList<ArchiveNode> _listed = [];

    /// <summary>The way the current folder is listed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Items), nameof(IsFolderEmpty), nameof(EmptyText), nameof(ShowsSeveralFolders))]
    public partial ItemsView CurrentView { get; private set; }

    /// <summary>True while the list has items from several folders.</summary>
    public bool ShowsSeveralFolders => IsSearching || CurrentView.HasSeveralFolders;

    /// <summary>What the details sidebar shows: the selection, or the open archive or folder.</summary>
    [ObservableProperty]
    public partial ItemDetails Details { get; private set; }

    partial void OnSelectedItemsChanged(IReadOnlyList<ArchiveNode> value) => UpdateDetails();

    // Both run before the change is announced, so Items is up to date by then.
    partial void OnCurrentFolderChanged(ArchiveNode? value)
    {
        ListItems();
        UpdateDetails();
    }

    partial void OnCurrentViewChanged(ItemsView value) => ListItems();

    /// <summary>Lists the archive in another way.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void SetView(ItemsView view)
    {
        SelectedItems = [];
        CurrentView = view;
        Settings.View = view.Id;
        if (HasArchive && !IsSearching)
        {
            ShowFolderStatus();
        }
    }

    /// <summary>Switches between the folders and one list of all files.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ToggleFlat() => SetView(CurrentView.Id == "flat" ? Extensions.Views[0] : FindView("flat"));

    /// <summary>Shows or hides a column.</summary>
    [RelayCommand]
    private void ToggleColumn(ListColumn column) => Settings.ShowColumn(Extensions.Columns, column, !IsColumnShown(column));

    /// <summary>True if the user wants to see a column.</summary>
    public bool IsColumnShown(ListColumn column) => Settings.IsColumnShown(column);

    /// <summary>Sets how many controls the dialogs show.</summary>
    [RelayCommand]
    private void SetLevel(ControlLevel level) => Settings.Level = level;

    /// <summary>Opens the settings.</summary>
    /// <param name="page">The page to start on, or null for the first one.</param>
    [RelayCommand]
    private Task ShowSettingsAsync(SettingsPage? page) => _dialogs.ShowSettingsAsync(page ?? SettingsPage.General);

    private ItemsView FindView(string id) => Extensions.Views.FirstOrDefault(v => v.Id == id) ?? Extensions.Views[0];

    private void ListItems()
    {
        if (CurrentFolder is not { } folder)
        {
            _listed = [];
            return;
        }

        try
        {
            _listed = CurrentView == Extensions.Views[0] ? folder.Children : [.. CurrentView.Select(folder).OfType<ArchiveNode>().Order(Comparer<ArchiveNode>.Create(ArchiveNode.Compare))];
        }
        catch (Exception)
        {
            // A view from a plugin can fail in any way. The folder itself can always be shown.
            _listed = folder.Children;
        }
    }

    [RelayCommand]
    private void ToggleDetails() => Settings.ShowDetails = !Settings.ShowDetails;

    [RelayCommand]
    private void TogglePlaces() => Settings.ShowPlaces = !Settings.ShowPlaces;

    [RelayCommand]
    private void ToggleStatusBar() => Settings.ShowStatusBar = !Settings.ShowStatusBar;

    [RelayCommand]
    private void ToggleHidden() => Settings.ShowHidden = !Settings.ShowHidden;

    [RelayCommand]
    private void SetTheme(AppTheme theme) => Settings.Theme = theme;

    /// <summary>Shows the open archive, the selected file or the current folder in the system's file manager.</summary>
    [RelayCommand(CanExecute = nameof(HasFile))]
    private Task RevealAsync() => OutermostPath is { } archive
        ? _dialogs.RevealAsync(archive)
        : _dialogs.RevealAsync(Start.SelectedItems is [var item, ..] ? item.Path : Start.CurrentPath);

    /// <summary>Shows a place or a recent archive in the system's file manager.</summary>
    [RelayCommand]
    private Task RevealPathAsync(string path) => _dialogs.RevealAsync(path);

    /// <summary>Asks for folders and adds them to the places.</summary>
    [RelayCommand]
    private async Task AddPlacesAsync() => Start.AddPlaces(await _dialogs.PickFoldersAsync());

    /// <summary>Copies the paths of the selected items, one per line; without a selection, that of the archive or folder.</summary>
    [RelayCommand]
    private Task CopyPathAsync()
    {
        IEnumerable<string> paths = _archive is null ? Start.SelectedItems.Select(i => i.Path) : SelectedItems.Select(n => n.FullPath);
        string text = string.Join(Environment.NewLine, paths);
        return _dialogs.CopyTextAsync(text.Length > 0 ? text : OutermostPath ?? Link?.Address.AbsoluteUri ?? Start.CurrentPath);
    }

    private void UpdateDetails()
    {
        Details = CreateDetails();
        UpdateStatusFacts();
    }

    private ItemDetails CreateDetails() => _archive is { } archive && CurrentFolder is not null
        ? ItemDetails.Of(archive, CurrentFolder.PathFromRoot()[0], SelectedItems, HasOuter ? OutermostPath ?? NameOf(Outermost!) : null,
            EncryptionName, IsCopyOrLink && !HasOuter ? OutermostPath : null, Link?.Address.Host)
        : ItemDetails.Of(Start.CurrentPath, Start.Items, Start.SelectedItems);
}