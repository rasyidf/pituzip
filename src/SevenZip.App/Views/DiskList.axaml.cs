using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>The files of a folder on disk. Its data context is the window's <see cref="MainWindowViewModel"/>.</summary>
public sealed partial class DiskList : UserControl
{
    /// <summary>Creates the list.</summary>
    public DiskList()
    {
        InitializeComponent();
        RevealItem.Header = MainMenu.FileManagerLabel;
        DiskGrid.SelectionChanged += (_, _) => UpdateSelection();
        DiskGrid.DoubleTapped += OnGridDoubleTapped;
        ListMenu.Attach(DiskGrid);
        DragOut.Attach(DiskGrid, () => ViewModel);

        // Tunnel, because the grid itself uses Enter to move to the next row.
        DiskGrid.AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>The file list.</summary>
    internal DataGrid Grid => DiskGrid;

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } viewModel)
        {
            viewModel.Settings.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName is nameof(AppSettings.Presets) or nameof(AppSettings.Format))
                {
                    viewModel.UpdateQuickLabel();
                    ShowPresets(viewModel);
                }
            };
            ShowPresets(viewModel);
            viewModel.Start.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName == nameof(StartPageViewModel.HasSelection))
                {
                    ShowPresets(viewModel);
                }

                if (change.PropertyName == nameof(StartPageViewModel.ItemToShow) && viewModel.Start.ItemToShow is { } item)
                {
                    // A list that was hidden until now has no rows to select before the next layout.
                    Dispatcher.UIThread.Post(() => Select(item), DispatcherPriority.Background);
                }
            };
        }
    }

    private void ShowPresets(MainWindowViewModel viewModel)
    {
        PresetMenu.IsVisible = viewModel.Start.HasSelection && viewModel.Settings.Presets.Count > 0;
        if (PresetMenu.Items.OfType<MenuItem>().Select(i => i.CommandParameter).SequenceEqual(viewModel.Settings.Presets))
        {
            return;
        }

        PresetMenu.Items.Clear();
        foreach (CompressPreset preset in viewModel.Settings.Presets)
        {
            // An underscore would mark the next letter as a shortcut key.
            PresetMenu.Items.Add(new MenuItem { Header = preset.Name.Replace("_", "__"), Command = viewModel.CompressWithPresetCommand, CommandParameter = preset });
        }
    }

    private void Select(DiskItem item)
    {
        // The user may have gone on in the meantime.
        if (ViewModel?.Start is { } start && start.ItemToShow == item && start.Items.Contains(item))
        {
            DiskGrid.SelectedItem = item;
            DiskGrid.ScrollIntoView(item, null);
        }
    }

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
            if (viewModel.GoUpCommand.CanExecute(null))
            {
                viewModel.GoUpCommand.Execute(null);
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