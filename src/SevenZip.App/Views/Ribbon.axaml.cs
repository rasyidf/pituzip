using System.Windows.Input;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>The compact ribbon: a row of tabs and one row of commands. Its data context is that of the window.</summary>
public sealed partial class Ribbon : UserControl
{
    private bool _isConnected;

    /// <summary>Creates the ribbon.</summary>
    public Ribbon()
    {
        InitializeComponent();
        RevealText.Text = MainMenu.FileManagerLabel;
        ChecksumButton.Flyout = new MenuFlyout();
        ListButton.Flyout = new MenuFlyout();
        ColumnsButton.Flyout = new MenuFlyout();
    }

    /// <summary>Height of the title bar of macOS. The system puts the window buttons in the middle of that, whatever the app asks for.</summary>
    internal const double TitleBarHeight = 28;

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
        ]);
        FillViews(viewModel);
        FillColumns(viewModel);

        // Later, as the item that caused the change is still handling its click.
        viewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(MainWindowViewModel.CurrentView))
            {
                Dispatcher.UIThread.Post(() => FillViews(viewModel));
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