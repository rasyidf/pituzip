using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using SevenZip.App.Models;
using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>Shown while no archive is open. Its data context is the window's <see cref="MainWindowViewModel"/>.</summary>
public sealed partial class StartPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public StartPage()
    {
        InitializeComponent();
        RevealItem.Header = MainMenu.FileManagerLabel;
        DiskGrid.SelectionChanged += (_, _) => UpdateSelection();
        DiskGrid.DoubleTapped += OnGridDoubleTapped;

        // Tunnel, because the grid itself uses Enter to move to the next row.
        DiskGrid.AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>The file list.</summary>
    internal DataGrid Grid => DiskGrid;

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void UpdateSelection()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.Start.SelectedItems = [.. DiskGrid.SelectedItems.OfType<DiskItem>()];
        }
    }

    private void OnGridDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Ignore double clicks on headers and scroll bars.
        if ((e.Source as Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext is DiskItem item)
        {
            Open(item);
        }
    }

    private void OnOpenSelected(object? sender, RoutedEventArgs e) => Open(DiskGrid.SelectedItem as DiskItem);

    private void OnExtractSelected(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel && viewModel.ExtractDiskItemCommand.CanExecute(null))
        {
            viewModel.ExtractDiskItemCommand.Execute(DiskGrid.SelectedItem as DiskItem);
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        KeyModifiers command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && DiskGrid.SelectedItems.Count == 1)
        {
            Open(DiskGrid.SelectedItem as DiskItem);
            e.Handled = true;
        }
        else if (ViewModel is { } viewModel && (e.Key == Key.Back || (e.Key == Key.Up && e.KeyModifiers == command)))
        {
            if (viewModel.Start.UpCommand.CanExecute(null))
            {
                viewModel.Start.UpCommand.Execute(null);
            }

            e.Handled = true;
        }
    }

    private void Open(DiskItem? item)
    {
        if (ViewModel is { } viewModel && viewModel.OpenDiskItemCommand.CanExecute(item))
        {
            viewModel.OpenDiskItemCommand.Execute(item);
        }
    }
}