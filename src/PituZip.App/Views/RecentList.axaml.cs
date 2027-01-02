using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using FluentAvalonia.UI.Controls;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.ViewModels;

namespace PituZip.App.Views;

/// <summary>The recently opened archives, on the start page and in the sidebar of the explorer.</summary>
public sealed partial class RecentList : UserControl
{
    /// <summary>Defines <see cref="CanCollapse"/>.</summary>
    public static readonly StyledProperty<bool> CanCollapseProperty = AvaloniaProperty.Register<RecentList, bool>(nameof(CanCollapse));

    private AppSettings? _settings;

    /// <summary>Creates the list.</summary>
    public RecentList() => InitializeComponent();

    /// <summary>True if the heading opens and closes the list, as in the sidebar.</summary>
    public bool CanCollapse
    {
        get => GetValue(CanCollapseProperty);
        set => SetValue(CanCollapseProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CanCollapseProperty)
        {
            Update();
        }
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _settings?.PropertyChanged -= OnSettingsChanged;
        _settings = (DataContext as MainWindowViewModel)?.Settings;
        _settings?.PropertyChanged += OnSettingsChanged;
        Update();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.RecentOpen))
        {
            Update();
        }
    }

    private void Update()
    {
        bool isOpen = !CanCollapse || _settings?.RecentOpen != false;
        TitleText.IsVisible = !CanCollapse;
        Toggle.IsVisible = CanCollapse;
        Arrow.Symbol = isOpen ? FASymbol.ChevronDown : FASymbol.ChevronRight;
        Body.IsVisible = isOpen;
        ClearRecentButton.Opacity = isOpen ? 1 : 0;
        ClearRecentButton.IsHitTestVisible = isOpen;
        ClearRecentButton.Focusable = isOpen;
    }

    private void OnToggle(object? sender, RoutedEventArgs e) => _settings?.RecentOpen = !_settings.RecentOpen;

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control { DataContext: RecentArchive item } line || DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        e.Handled = true;
        new MenuFlyout
        {
            ItemsSource = new Control[]
            {
                new MenuItem { Header = Tr.Get("common.actions.open"), Command = viewModel.OpenRecentCommand, CommandParameter = item },
                new MenuItem { Header = MainMenu.FileManagerLabel, Command = viewModel.RevealPathCommand, CommandParameter = item.Path },
                new Separator(),
                new MenuItem { Header = Tr.Get("recent.tips.remove"), Command = viewModel.Start.RemoveRecentCommand, CommandParameter = item },
            },
        }.ShowAt(line, showAtPointer: true);
    }
}