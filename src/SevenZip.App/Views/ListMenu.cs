using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SevenZip.App.Views;

/// <summary>Makes the context menu of a list fit what was clicked.</summary>
internal static class ListMenu
{
    /// <summary>
    /// Selects the row that is clicked, or nothing if there is none, before the menu opens. Its items follow the selection.
    /// </summary>
    /// <param name="grid">The list. Its <see cref="Control.ContextFlyout"/> is set separately.</param>
    public static void Attach(DataGrid grid) =>
        grid.AddHandler(Control.ContextRequestedEvent, (_, e) => OnRequested(grid, e), RoutingStrategies.Tunnel);

    private static void OnRequested(DataGrid grid, ContextRequestedEventArgs e)
    {
        // From the keyboard, the menu is for what is selected.
        if (!e.TryGetPosition(grid, out _) || e.Source is not Visual source)
        {
            return;
        }

        if (source.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext is { } item)
        {
            if (!grid.SelectedItems.Contains(item))
            {
                grid.SelectedItem = item;
            }
        }
        else if (source.FindAncestorOfType<DataGridColumnHeader>(includeSelf: true) is not null
            || source.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null)
        {
            e.Handled = true;
        }
        else
        {
            grid.SelectedItem = null;
        }
    }
}