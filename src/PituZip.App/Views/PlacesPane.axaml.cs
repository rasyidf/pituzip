using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using FluentAvalonia.UI.Controls;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.ViewModels;

namespace PituZip.App.Views;

/// <summary>The sidebar of the explorer: common folders and recent archives. Each part can be closed, and the line between them moves.</summary>
public sealed partial class PlacesPane : UserControl
{
    // What stays of each part while the other one grows.
    private const double MinPlaces = 56;
    private const double MinRecent = 110;

    private AppSettings? _settings;

    /// <summary>Creates the pane.</summary>
    public PlacesPane()
    {
        InitializeComponent();
        Splitter.DragCompleted += (_, _) => StoreHeight();
        Splitter.KeyUp += (_, e) =>
        {
            if (e.Key is Key.Up or Key.Down)
            {
                StoreHeight();
            }
        };
        Splitter.DoubleTapped += (_, _) =>
        {
            _settings?.PlacesHeight = null;
            UpdateRows();
        };
        Sections.SizeChanged += (_, _) => UpdateRows();

        // A right click is for the menu. It must not go to the place, as that closes the open archive.
        PlaceList.AddHandler(PointerPressedEvent, (_, e) => e.Handled = e.Properties.IsRightButtonPressed, RoutingStrategies.Tunnel);
        PlaceList.ContextRequested += OnContextRequested;
    }

    /// <summary>The picture for each kind of place.</summary>
    public static IValueConverter Icons { get; } = new FuncValueConverter<PlaceKind, FASymbol>(kind => kind switch
    {
        PlaceKind.Home => FASymbol.Home,
        PlaceKind.Desktop => FASymbol.ShareScreen,
        PlaceKind.Documents => FASymbol.Document,
        PlaceKind.Downloads => FASymbol.Download,
        PlaceKind.Cloud => FASymbol.Cloud,
        PlaceKind.Disk => FASymbol.MapDrive,
        _ => FASymbol.Folder,
    });

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _settings?.PropertyChanged -= OnSettingsChanged;
        _settings = (DataContext as MainWindowViewModel)?.Settings;
        _settings?.PropertyChanged += OnSettingsChanged;
        UpdateRows();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.PlacesOpen) or nameof(AppSettings.RecentOpen) or nameof(AppSettings.PlacesHeight))
        {
            UpdateRows();
        }
    }

    private void UpdateRows()
    {
        bool places = _settings?.PlacesOpen != false;
        bool recent = _settings?.RecentOpen != false;
        Arrow.Symbol = places ? FASymbol.ChevronDown : FASymbol.ChevronRight;
        PlaceList.IsVisible = places;
        Splitter.IsVisible = places && recent;

        double room = Math.Max(MinPlaces, Sections.Bounds.Height - 40 - MinRecent);
        double? height = places && recent ? _settings?.PlacesHeight : null;
        PlaceList.MaxHeight = height is not null ? double.PositiveInfinity : Math.Max(MinPlaces, recent ? room * 0.75 : Sections.Bounds.Height - 80);
        RowDefinition row = Sections.RowDefinitions[1];
        row.MinHeight = places && recent ? MinPlaces : 0;
        row.MaxHeight = places && recent ? room : double.PositiveInfinity;
        row.Height = height is { } pixels ? new GridLength(Math.Clamp(pixels, MinPlaces, room)) : GridLength.Auto;
    }

    private void StoreHeight()
    {
        if (Sections.RowDefinitions[1].Height is { IsAbsolute: true } height)
        {
            _settings?.PlacesHeight = height.Value;
        }
    }

    private void OnToggle(object? sender, RoutedEventArgs e) => _settings?.PlacesOpen = !_settings.PlacesOpen;

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: Place place } line
            || DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        e.Handled = true;
        StartPageViewModel start = viewModel.Start;
        new MenuFlyout
        {
            ItemsSource = new Control[]
            {
                new MenuItem { Header = MainMenu.FileManagerLabel, Command = viewModel.RevealPathCommand, CommandParameter = place.Path },
                new Separator(),
                new MenuItem { Header = Tr.Get("places.actions.up"), Command = start.MovePlaceUpCommand, CommandParameter = place },
                new MenuItem { Header = Tr.Get("places.actions.down"), Command = start.MovePlaceDownCommand, CommandParameter = place },
                new MenuItem { Header = place.IsAdded ? Tr.Get("common.actions.remove") : Tr.Get("places.actions.hide"), Command = start.RemovePlaceCommand, CommandParameter = place },
                new Separator(),
                new MenuItem { Header = Tr.Get("places.actions.manage"), Command = viewModel.ShowSettingsCommand, CommandParameter = SettingsPage.Explorer },
            },
        }.ShowAt(line, showAtPointer: true);
    }
}