using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

using SevenZip.App.Models;
using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>The archive browser window.</summary>
public sealed partial class MainWindow : Window
{
    private MainMenu? _menu;

    /// <summary>Creates the window. Set the data context to a <see cref="MainWindowViewModel"/>.</summary>
    public MainWindow()
    {
        InitializeComponent();
        if (OperatingSystem.IsMacOS())
        {
            UseOwnTitleBar();
        }

        Opened += async (_, _) => await RefreshStartPageAsync();
        Activated += async (_, _) => await RefreshStartPageAsync();
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDragLeaveHandler(this, (_, _) => DropHint.IsVisible = false);
        DragDrop.AddDropHandler(this, OnDrop);
        ItemsGrid.SelectionChanged += (_, _) => UpdateSelection();
        ItemsGrid.DoubleTapped += OnGridDoubleTapped;

        // Tunnel, because the grid itself uses Enter to move to the next row.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Selects everything in the visible list.</summary>
    internal void SelectAll()
    {
        DataGrid grid = ViewModel?.HasArchive == true ? ItemsGrid : StartView.Grid;
        grid.Focus();
        grid.SelectAll();
    }

    /// <summary>Moves the cursor to the search box.</summary>
    internal void FocusSearch()
    {
        if (ViewModel?.HasArchive == true)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } viewModel && _menu is null)
        {
            _menu = MainMenu.Attach(this, viewModel, WindowMenu);

            // Search results come from several folders. Columns cannot be bound, as they are not part of the window's tree.
            viewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainWindowViewModel.IsSearching))
                {
                    ItemsGrid.Columns[^1].IsVisible = viewModel.IsSearching;
                }
            };
        }
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    /// <summary>
    /// Draws the title bar as part of the window, so it has the same colour as the rest. macOS still
    /// provides the window buttons and moves the window when the bar is dragged.
    /// </summary>
    private void UseOwnTitleBar()
    {
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = TitleBar.Height;
        TitleBar.IsVisible = true;
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                TitleBar.IsVisible = WindowState != WindowState.FullScreen;
            }
        };
    }

    /// <summary>Picks up files that changed while another app was in use.</summary>
    private Task RefreshStartPageAsync() => ViewModel is { HasArchive: false } viewModel ? viewModel.Start.RefreshAsync() : Task.CompletedTask;

    private void UpdateSelection()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.SelectedItems = [.. ItemsGrid.SelectedItems.OfType<ArchiveNode>()];
        }
    }

    private void OnGridDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Ignore double clicks on headers and scroll bars.
        if ((e.Source as Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext is ArchiveNode node)
        {
            Open(node);
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        KeyModifiers command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (_menu?.HandleKey(e) == true)
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && viewModel.IsBusy)
        {
            Execute(viewModel.CancelCommand, null, e);
        }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocusWithin)
        {
            viewModel.SearchText = string.Empty;
            ItemsGrid.Focus();
            e.Handled = true;
        }
        else if (ItemsGrid.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && ItemsGrid.SelectedItem is ArchiveNode node)
            {
                Open(node);
                e.Handled = true;
            }
            else if (e.Key == Key.Delete || (e.Key == Key.Back && e.KeyModifiers == command))
            {
                Execute(viewModel.DeleteCommand, null, e);
            }
            else if (e.Key == Key.F2)
            {
                Execute(viewModel.RenameCommand, null, e);
            }
            else if (e.Key == Key.Back || (e.Key == Key.Up && e.KeyModifiers == command))
            {
                Execute(viewModel.UpCommand, null, e);
            }
        }
    }

    private void Open(ArchiveNode node)
    {
        if (ViewModel is { } viewModel && viewModel.OpenItemCommand.CanExecute(node))
        {
            viewModel.OpenItemCommand.Execute(node);
            ItemsGrid.Focus();
        }
    }

    private void OnOpenSelected(object? sender, RoutedEventArgs e)
    {
        if (ItemsGrid.SelectedItem is ArchiveNode node)
        {
            Open(node);
        }
    }

    private static void Execute(System.Windows.Input.ICommand command, object? parameter, KeyEventArgs e)
    {
        if (command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }

        e.Handled = true;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        bool accept = ViewModel is { IsBusy: false } && e.DataTransfer.Contains(DataFormat.File);
        bool open = IsOverOpen(e);
        DropOpen.IsEnabled = CanOpen(e);
        DropOpen.Classes.Set("target", open);
        DropAdd.Classes.Set("target", !open);
        DropHint.IsVisible = accept;
        e.DragEffects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DropHint.IsVisible = false;
        e.Handled = true;
        string[] paths = LocalPaths(e);
        if (paths.Length == 0 || ViewModel is not { } viewModel)
        {
            return;
        }

        if (IsOverOpen(e))
        {
            await viewModel.OpenPathAsync(paths[0]);
        }
        else
        {
            await viewModel.AddOrCompressAsync(paths);
        }
    }

    /// <summary>Only a single file can be an archive to open; anything else is always added.</summary>
    private static bool CanOpen(DragEventArgs e) => LocalPaths(e) is [var path] && !Directory.Exists(path);

    private bool IsOverOpen(DragEventArgs e) => CanOpen(e) && e.GetPosition(this).X < Bounds.Width / 2;

    private static string[] LocalPaths(DragEventArgs e) =>
        [.. (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>()];
}