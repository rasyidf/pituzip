using System.Windows.Input;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;

using FluentAvalonia.UI.Controls;

using SevenZip.App.Services;
using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>The compact ribbon: a row of tabs and one row of commands. Its data context is that of the window.</summary>
public sealed partial class Ribbon : UserControl
{
    private bool _isConnected;
    private bool _hadArchive;

    // The tab to come back to from the start page.
    private RadioButton _explorerTab;

    /// <summary>Creates the ribbon.</summary>
    public Ribbon()
    {
        InitializeComponent();
        ToolTip.SetTip(RevealButton, MainMenu.FileManagerLabel);
        AutomationProperties.SetName(RevealButton, MainMenu.FileManagerLabel);
        ChecksumButton.Flyout = new MenuFlyout();
        ListButton.Flyout = new MenuFlyout();
        ColumnsButton.Flyout = new MenuFlyout();
        _explorerTab = HomeTab;
        foreach (RadioButton tab in new[] { StartTab, HomeTab, ArchiveTab, ViewTab })
        {
            tab.IsCheckedChanged += (_, _) => OnTabChanged(tab);
        }

        ThemeButton.Click += (_, _) => ViewModel?.SetThemeCommand.Execute(IsDark ? AppTheme.Light : AppTheme.Dark);
        ActualThemeVariantChanged += (_, _) => UpdateThemeButton();
        UpdateThemeButton();
        SizeChanged += (_, e) => Classes.Set("narrow", e.NewSize.Width < WidthForAllLabels);
    }

    // The Archive tab is the widest, more so with a number of selected items.
    private const double WidthForAllLabels = 1020;

    /// <summary>Height of the title bar of macOS. The system puts the window buttons in the middle of that, whatever the app asks for.</summary>
    internal const double TitleBarHeight = 28;

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    /// <summary>The button for the menu, where there is no system menu bar.</summary>
    internal Button Menu => MenuButton;

    /// <summary>Shows the window title, with or without room for the window buttons of macOS.</summary>
    /// <param name="hasWindowButtons">True to keep the left end free.</param>
    internal void UseAsTitleBar(bool hasWindowButtons)
    {
        TitleText.IsVisible = true;
        TabRow.Height = TitleBarHeight;
        TabRow.Padding = new Thickness(hasWindowButtons ? 80 : 8, 0, 8, 0);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_isConnected || DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        // Plugins add to these menus. They have to be complete before they open: macOS takes the size of the menu before
        // Opening is raised, so items that are added then stay out of sight.
        _isConnected = true;
        Fill(ChecksumButton,
        [
            .. viewModel.Extensions.Checksums.Select(c => Item(c.Name + "…", viewModel.ChecksumCommand, c)),
            new Separator(),
            Item("All…", viewModel.AllChecksumsCommand, null),
            new Separator(),
            Item("Create SHA-256 file", viewModel.CreateChecksumFileCommand, null),
            Item("Check files…", viewModel.CheckChecksumFileCommand, null),
        ]);
        FillViews(viewModel);
        FillColumns(viewModel);
        ShowTab(viewModel);

        viewModel.ArchiveOpened += (_, _) => ArchiveTab.IsChecked = true;

        // Later, as the item that caused the change is still handling its click.
        viewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(MainWindowViewModel.CurrentView))
            {
                Dispatcher.UIThread.Post(() => FillViews(viewModel));
            }
            else if (change.PropertyName == nameof(MainWindowViewModel.IsExplorer))
            {
                ShowTab(viewModel);
            }
            else if (change.PropertyName == nameof(MainWindowViewModel.HasArchive) && _hadArchive != viewModel.HasArchive)
            {
                _hadArchive = viewModel.HasArchive;
                if (!_hadArchive && _explorerTab == ArchiveTab)
                {
                    // The folder on disk is shown again. On the start page, this is for later.
                    _explorerTab = HomeTab;
                    ShowTab(viewModel);
                }
            }
        };
        viewModel.Settings.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(viewModel.Settings.Columns))
            {
                Dispatcher.UIThread.Post(() => FillColumns(viewModel));
            }
        };
    }

    /// <summary>Selects the tab of the view, which also changes without the ribbon, such as when an archive opens.</summary>
    private void ShowTab(MainWindowViewModel viewModel) => (viewModel.IsExplorer ? _explorerTab : StartTab).IsChecked = true;

    private void OnTabChanged(RadioButton tab)
    {
        if (tab.IsChecked != true || ViewModel is not { } viewModel)
        {
            return;
        }

        bool isStart = tab == StartTab;
        if (!isStart)
        {
            _explorerTab = tab;
        }

        if (viewModel.IsExplorer == isStart)
        {
            (isStart ? viewModel.ShowStartCommand : viewModel.ShowExplorerCommand).Execute(null);
        }
    }

    private void UpdateThemeButton()
    {
        ThemeIcon.Symbol = IsDark ? FASymbol.WeatherSunny : FASymbol.WeatherMoon;
        string label = IsDark ? "Use light mode" : "Use dark mode";
        ToolTip.SetTip(ThemeButton, label);
        AutomationProperties.SetName(ThemeButton, label);
    }

    private void FillViews(MainWindowViewModel viewModel) => Fill(ListButton,
        [.. viewModel.Extensions.Views.Select(v => Item(v.Title, viewModel.SetViewCommand, v, viewModel.CurrentView == v))]);

    private void FillColumns(MainWindowViewModel viewModel) => Fill(ColumnsButton,
        [.. viewModel.Extensions.Columns.Select(c => Item(c.Header, viewModel.ToggleColumnCommand, c, viewModel.IsColumnShown(c)))]);

    private static void Fill(DropDownButton button, Control[] items) => ((MenuFlyout)button.Flyout!).ItemsSource = items;

    private static MenuItem Item(string header, ICommand command, object? parameter, bool? isChecked = null) => new()
    {
        Header = header,
        Command = command,
        CommandParameter = parameter,
        ToggleType = isChecked is null ? MenuItemToggleType.None : MenuItemToggleType.CheckBox,
        IsChecked = isChecked ?? false,
    };
}