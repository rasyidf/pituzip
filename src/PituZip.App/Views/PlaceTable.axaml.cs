using Avalonia.Controls;
using Avalonia.Interactivity;

using PituZip.App.Models;
using PituZip.App.Services;

namespace PituZip.App.Views;

/// <summary>A line of the table with places.</summary>
/// <param name="Place">The place.</param>
/// <param name="IsShown">True if it is in the sidebar.</param>
/// <param name="CanMoveUp">False for the first one.</param>
/// <param name="CanMoveDown">False for the last one.</param>
public sealed record PlaceRow(Place Place, bool IsShown, bool CanMoveUp, bool CanMoveDown);

/// <summary>The places of the sidebar in the settings: which ones to show, in what order, and folders of the user.</summary>
public sealed partial class PlaceTable : UserControl
{
    private PlaceBook? _places;
    private IDialogService? _dialogs;

    /// <summary>Creates an empty table.</summary>
    public PlaceTable() => InitializeComponent();

    /// <summary>Fills the table.</summary>
    /// <param name="places">The places.</param>
    /// <param name="dialogs">Asks for folders.</param>
    internal void Show(PlaceBook places, IDialogService dialogs)
    {
        (_places, _dialogs) = (places, dialogs);
        Refresh();
    }

    /// <summary>Shows the places as they are now.</summary>
    internal void Refresh()
    {
        if (_places is null)
        {
            return;
        }

        IReadOnlyList<Place> all = _places.All;
        PlaceRow[] rows = [.. all.Select((p, i) => new PlaceRow(p, _places.IsShown(p), i > 0, i < all.Count - 1))];

        // New rows would take the keyboard focus away.
        if (RowList.ItemsSource is not PlaceRow[] shown || !shown.SequenceEqual(rows))
        {
            RowList.ItemsSource = rows;
        }
    }

    private static Place PlaceOf(object? sender) => ((PlaceRow)((Control)sender!).DataContext!).Place;

    private void OnShow(object? sender, RoutedEventArgs e) => _places?.Show(PlaceOf(sender), ((CheckBox)sender!).IsChecked == true);

    private void OnRemove(object? sender, RoutedEventArgs e) => _places?.Remove(PlaceOf(sender));

    private void OnUp(object? sender, RoutedEventArgs e) => _places?.Move(PlaceOf(sender), -1, _places.All);

    private void OnDown(object? sender, RoutedEventArgs e) => _places?.Move(PlaceOf(sender), 1, _places.All);

    private async void OnAdd(object? sender, RoutedEventArgs e)
    {
        if (_places is { } places && _dialogs is not null)
        {
            foreach (string folder in await _dialogs.PickFoldersAsync())
            {
                places.Add(folder);
            }
        }
    }
}