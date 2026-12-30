using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>
/// Drags the selected items of a list to the desktop, the file manager or another app. Items of an archive are unpacked while
/// the button is held. If that takes longer than the user waits, the next drag starts at once.
/// </summary>
internal sealed class DragOut
{
    private const double MinDistance = 6;

    private readonly DataGrid _grid;
    private readonly Func<MainWindowViewModel?> _viewModel;
    private PointerPressedEventArgs? _press;
    private Point _start;
    private object? _onlySelect;
    private Task<IReadOnlyList<IStorageItem>>? _items;

    private DragOut(DataGrid grid, Func<MainWindowViewModel?> viewModel)
    {
        _grid = grid;
        _viewModel = viewModel;
    }

    /// <summary>True while files are dragged from any list of this app.</summary>
    public static bool IsActive { get; private set; }

    /// <summary>Hands the files to the system. Replaced in tests, which have no other app to drop on.</summary>
    internal static Func<PointerPressedEventArgs, DataTransfer, Task> Start { get; set; } =
        (press, data) => DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy);

    /// <summary>Lets the user drag the selected rows of a list.</summary>
    /// <param name="grid">The list. Its rows are selected as usual.</param>
    /// <param name="viewModel">Knows the files of the selection.</param>
    public static void Attach(DataGrid grid, Func<MainWindowViewModel?> viewModel)
    {
        var drag = new DragOut(grid, viewModel);
        grid.AddHandler(InputElement.PointerPressedEvent, drag.OnPressed, RoutingStrategies.Tunnel);

        // From the window, as the list is disabled while items are unpacked and gets no events then.
        grid.AttachedToVisualTree += (_, _) =>
        {
            TopLevel window = TopLevel.GetTopLevel(grid)!;
            window.AddHandler(InputElement.PointerMovedEvent, drag.OnMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
            window.AddHandler(InputElement.PointerReleasedEvent, drag.OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        };
        grid.DetachedFromVisualTree += (_, e) =>
        {
            if (TopLevel.GetTopLevel(e.AttachmentPoint as Visual) is { } window)
            {
                window.RemoveHandler(InputElement.PointerMovedEvent, drag.OnMoved);
                window.RemoveHandler(InputElement.PointerReleasedEvent, drag.OnReleased);
            }
        };
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        Reset();
        if (e.GetCurrentPoint(_grid).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed
            || (e.Source as Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext is not { } item)
        {
            return;
        }

        _press = e;
        _start = e.GetPosition(null);

        // The list would select only this row now. That has to wait: the user may want to drag all that is selected.
        if (e.KeyModifiers == KeyModifiers.None && _grid.SelectedItems.Count > 1 && _grid.SelectedItems.Contains(item))
        {
            _onlySelect = item;
            _grid.Focus();
            e.Handled = true;
        }
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press)
        {
            return;
        }

        if (!e.GetCurrentPoint(null).Properties.IsLeftButtonPressed)
        {
            Reset();
            return;
        }

        Point way = e.GetPosition(null) - _start;
        if (_items is null && Math.Max(Math.Abs(way.X), Math.Abs(way.Y)) >= MinDistance)
        {
            _items = FindItemsAsync();
            WatchAsync(press, _items);
        }

        // Only here and not when the files are ready: the system wants to start from an event of the mouse.
        if (_items is { IsCompletedSuccessfully: true, Result: { Count: > 0 } items })
        {
            Reset();
            StartAsync(press, items);
        }
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_items is null && _onlySelect is { } item)
        {
            // The item may be the first of the selection already, and setting it again would change nothing.
            _grid.SelectedItems.Clear();
            _grid.SelectedItem = item;
        }

        Reset();
    }

    private void Reset()
    {
        _press = null;
        _onlySelect = null;
        _items = null;
    }

    private async Task<IReadOnlyList<IStorageItem>> FindItemsAsync()
    {
        if (_viewModel() is not { } viewModel || TopLevel.GetTopLevel(_grid) is not { } window)
        {
            return [];
        }

        return await window.StorageProvider.FindItemsAsync(await viewModel.GetSelectedFilesAsync());
    }

    private async void WatchAsync(PointerPressedEventArgs press, Task<IReadOnlyList<IStorageItem>> items)
    {
        bool wasReady = items.IsCompleted;
        if ((await items).Count > 0 && !wasReady && _press != press)
        {
            _viewModel()?.ShowReadyToDrag();
        }
    }

    private static async void StartAsync(PointerPressedEventArgs press, IReadOnlyList<IStorageItem> items)
    {
        var data = new DataTransfer();
        foreach (IStorageItem item in items)
        {
            data.Add(DataTransferItem.CreateFile(item));
        }

        IsActive = true;
        try
        {
            await Start(press, data);
        }
        finally
        {
            IsActive = false;
        }
    }
}

/// <summary>Finds files for the clipboard and for dragging.</summary>
internal static class StorageItems
{
    /// <summary>Finds files and folders by path. Those that do not exist are left out.</summary>
    public static async Task<IReadOnlyList<IStorageItem>> FindItemsAsync(this IStorageProvider storage, IReadOnlyList<string> paths)
    {
        var items = new List<IStorageItem>();
        foreach (string path in paths)
        {
            IStorageItem? item = Directory.Exists(path) ? await storage.TryGetFolderFromPathAsync(path) : await storage.TryGetFileFromPathAsync(path);
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return items;
    }
}