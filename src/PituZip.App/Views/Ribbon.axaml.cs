using System.Windows.Input;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using FluentAvalonia.UI.Controls;

using PituZip.App.Services;
using PituZip.App.ViewModels;
using PituZip.Plugins;

namespace PituZip.App.Views;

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
        _explorerTab = HomeTab;
        foreach (RadioButton tab in new[] { StartTab, HomeTab, ArchiveTab, ViewTab })
        {
            tab.IsCheckedChanged += (_, _) => OnTabChanged(tab);
        }

        ThemeButton.Click += (_, _) => ViewModel?.SetThemeCommand.Execute(IsDark ? AppTheme.Light : AppTheme.Dark);
        ActualThemeVariantChanged += (_, _) => UpdateThemeButton();
        UpdateThemeButton();
        SizeChanged += (_, _) => FitLabels();
    }

    // The labels get longer with a number of selected items.
    private const double SpareWidth = 60;

    /// <summary>Height of the title bar of macOS. The system puts the window buttons in the middle of that, whatever the app asks for.</summary>
    internal const double TitleBarHeight = 28;

    private const string IconOnly = "iconOnly";

    /// <summary>Leaves out some labels if the shown commands do not fit. How wide they are depends on the language.</summary>
    private void FitLabels()
    {
        if (new[] { HomeCommands, ArchiveCommands, ViewCommands }.FirstOrDefault(c => c.IsVisible) is { } commands)
        {
            Button[] buttons = [.. ShrinkOrder.Where(b => b.IsVisible && commands.IsVisualAncestorOf(b))];
            foreach (Button button in buttons)
            {
                button.Classes.Remove(IconOnly);
            }

            foreach (Button button in buttons)
            {
                if (Fits(commands))
                {
                    break;
                }

                button.Classes.Add(IconOnly);
            }
        }
    }

    /// <summary>The buttons that can do without their label, in the order in which they lose it: first those whose icon
    /// says the most, last those that only go in a narrow window in a language with long words.</summary>
    private Button[] ShrinkOrder =>
    [
        LinkButton, PreviewButton, AnalyzeButton,
        CloseButton, DeleteButton, ChecksumButton, ArchiveAnalyzeButton, RenameButton, ConvertButton, RescueButton,
        ArchiveAddButton, ArchiveTestButton, AddButton, CompressButton, TestButton,
    ];

    private bool Fits(StackPanel commands)
    {
        // Commands that were just shown can still have the size from before their labels came back or went away.
        foreach (Layoutable part in commands.GetVisualDescendants().OfType<Layoutable>())
        {
            part.InvalidateMeasure();
        }

        commands.InvalidateMeasure();
        commands.Measure(Size.Infinity);
        return commands.DesiredSize.Width + SpareWidth <= Bounds.Width;
    }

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

        // These have to be complete before they open: macOS takes the size of the menu before Opening is raised, so items that
        // are added then stay out of sight. They also have to stay the same: a menu that was open once keeps its first items.
        _isConnected = true;
        ChecksumButton.Flyout = CreateMenu(
        [
            .. viewModel.Extensions.Checksums.Select(c => Item(c.Name + "…", viewModel.ChecksumCommand, c)),
            new Separator(),
            Item(Tr.Get("common.actions.allChecksums"), viewModel.AllChecksumsCommand, null),
            new Separator(),
            Item(Tr.Get("common.actions.createSha256"), viewModel.CreateChecksumFileCommand, null),
            Item(Tr.Get("ribbon.buttons.checkFiles"), viewModel.CheckChecksumFileCommand, null),
        ]);
        AddViews(viewModel);
        AddColumns(viewModel);
        ShowTab(viewModel);

        viewModel.ArchiveOpened += (_, _) => ArchiveTab.IsChecked = true;

        viewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(MainWindowViewModel.CurrentView))
            {
                UpdateViews(viewModel);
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
    }

    /// <summary>Selects the tab of the view, which also changes without the ribbon, such as when an archive opens.</summary>
    private void ShowTab(MainWindowViewModel viewModel) => (viewModel.IsExplorer ? _explorerTab : StartTab).IsChecked = true;

    private void OnTabChanged(RadioButton tab)
    {
        if (tab.IsChecked != true || ViewModel is not { } viewModel)
        {
            return;
        }

        // The commands of the tab are shown by then.
        Dispatcher.UIThread.Post(FitLabels, DispatcherPriority.Loaded);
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
        string label = IsDark ? Tr.Get("ribbon.tips.lightMode") : Tr.Get("ribbon.tips.darkMode");
        ToolTip.SetTip(ThemeButton, label);
        AutomationProperties.SetName(ThemeButton, label);
    }

    private void AddViews(MainWindowViewModel viewModel)
    {
        foreach (ItemsView view in viewModel.Extensions.Views)
        {
            var button = new RadioButton { Content = view.Title, GroupName = Tr.Get("common.labels.view"), Tag = view };
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked == true && viewModel.CurrentView != view)
                {
                    viewModel.SetViewCommand.Execute(view);
                }
            };
            ViewSwitch.Children.Add(button);
        }

        UpdateViews(viewModel);
    }

    private void UpdateViews(MainWindowViewModel viewModel)
    {
        foreach (RadioButton button in ViewSwitch.Children.OfType<RadioButton>())
        {
            button.IsChecked = ReferenceEquals(button.Tag, viewModel.CurrentView);
        }
    }

    private void AddColumns(MainWindowViewModel viewModel)
    {
        List<MenuItem> toggles = [.. viewModel.Extensions.Columns.Select(c =>
        {
            MenuItem item = Item(c.Header, viewModel.ToggleColumnCommand, c);
            item.ToggleType = MenuItemToggleType.CheckBox;
            // The user often wants to change several.
            item.StaysOpenOnClick = true;
            return item;
        })];
        var reset = new MenuItem { Header = Tr.Get("ribbon.buttons.usualColumns"), StaysOpenOnClick = true };
        reset.Click += (_, _) => viewModel.Settings.Columns = null;
        ColumnsButton.Flyout = CreateMenu([.. toggles, new Separator(), reset]);

        // Later, as an item ticks itself while it handles its click.
        void UpdateLater() => Dispatcher.UIThread.Post(Update);
        void Update() => toggles.ForEach(i => i.IsChecked = viewModel.IsColumnShown((ListColumn)i.CommandParameter!));
        toggles.ForEach(i => i.Click += (_, _) => UpdateLater());
        viewModel.Settings.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(viewModel.Settings.Columns))
            {
                UpdateLater();
            }
        };
        Update();
    }

    private static MenuFlyout CreateMenu(Control[] items) => new() { ItemsSource = items };

    private static MenuItem Item(string header, ICommand command, object? parameter) =>
        new() { Header = header, Command = command, CommandParameter = parameter };
}