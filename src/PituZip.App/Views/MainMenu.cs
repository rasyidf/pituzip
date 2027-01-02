using System.Windows.Input;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.ViewModels;
using PituZip.Plugins;

namespace PituZip.App.Views;

/// <summary>
/// The application menu, from one definition: the system menu bar on macOS, a button in the window elsewhere.
/// </summary>
internal sealed class MainMenu
{
    private static readonly Item Separator = new("-");

    private readonly MainWindow _window;
    private readonly MainWindowViewModel _viewModel;
    private readonly Button _menuButton;
    private readonly bool _isSystemMenu;
    private readonly NativeMenu _nativeMenu = [];
    private IReadOnlyList<Item> _items = [];

    private MainMenu(MainWindow window, MainWindowViewModel viewModel, Button menuButton, bool isSystemMenu)
    {
        _window = window;
        _viewModel = viewModel;
        _menuButton = menuButton;
        _isSystemMenu = isSystemMenu;
    }

    /// <summary>Adds the menu to a window and keeps it up to date.</summary>
    /// <param name="window">The main window.</param>
    /// <param name="viewModel">Its view model.</param>
    /// <param name="menuButton">Gets the menu and is shown where there is no system menu bar.</param>
    /// <param name="isSystemMenu">True for the menu bar of the system, false for the button. Only tests choose: null is what this system has.</param>
    public static MainMenu Attach(MainWindow window, MainWindowViewModel viewModel, Button menuButton, bool? isSystemMenu = null)
    {
        var menu = new MainMenu(window, viewModel, menuButton, isSystemMenu ?? OperatingSystem.IsMacOS());
        menu.Rebuild();
        if (menu._isSystemMenu)
        {
            NativeMenu.SetMenu(window, menu._nativeMenu);
        }

        viewModel.Settings.PropertyChanged += (_, _) => menu.Rebuild();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.CurrentView) or nameof(MainWindowViewModel.IsExplorer))
            {
                menu.Rebuild();
            }
        };
        viewModel.Start.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartPageViewModel.Recent))
            {
                menu.Rebuild();
            }
        };
        return menu;
    }

    /// <summary>Runs the menu item that belongs to a key press, unless the system menu bar takes care of that.</summary>
    public bool HandleKey(KeyEventArgs e)
    {
        if (NativeMenu.GetIsNativeMenuExported(_window)
            || _items.SelectMany(top => top.SelfAndChildren()).FirstOrDefault(i => i.Gesture?.Matches(e) == true) is not { Command: { } command } item)
        {
            return false;
        }

        if (command.CanExecute(item.Parameter))
        {
            command.Execute(item.Parameter);
        }

        return true;
    }

    private void Rebuild()
    {
        _items = Build();
        if (_isSystemMenu)
        {
            // The system keeps the first menu it was given, so refill that one.
            _nativeMenu.Items.Clear();
            FillNative(_nativeMenu, _items);
        }
        else
        {
            _menuButton.Flyout = new MenuFlyout { ItemsSource = _items.Select(ToMenuItem).ToList() };
            _menuButton.IsVisible = true;
        }
    }

    private List<Item> Build()
    {
        MainWindowViewModel vm = _viewModel;
        AppSettings settings = vm.Settings;
        KeyModifiers command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        KeyModifiers commandShift = command | KeyModifiers.Shift;

        List<Item> recent = [.. vm.Start.Recent.Select(r => new Item(r.Name, vm.OpenRecentCommand, r))];
        recent.AddRange(recent.Count == 0 ? [new Item(Tr.Get("menu.file.noRecent"))] : [Separator, new Item(Tr.Get("menu.file.clearRecent"), vm.Start.ClearRecentCommand)]);

        List<Item> file =
        [
            new(Tr.Get("common.actions.openAsk"), vm.OpenCommand, Gesture: new KeyGesture(Key.O, command)),
            new(Tr.Get("common.actions.openLinkAsk"), vm.OpenFromLinkCommand, Gesture: new KeyGesture(Key.O, commandShift)),
            new(Tr.Get("menu.file.openRecent"), Children: recent),
            Separator,
            new(Tr.Get("menu.file.newFromFiles"), vm.NewFromFilesCommand, Gesture: new KeyGesture(Key.N, command)),
            new(Tr.Get("menu.file.newFromFolders"), vm.NewFromFoldersCommand, Gesture: new KeyGesture(Key.N, commandShift)),
            Separator,
            new(FileManagerLabel, vm.RevealCommand, Gesture: new KeyGesture(Key.R, commandShift)),
            new(Tr.Get("common.labels.checksum"), Children:
            [
                .. vm.Extensions.Checksums.Select(c => new Item(c.Name + "…", vm.ChecksumCommand, c)),
                Separator,
                new(Tr.Get("common.actions.allChecksums"), vm.AllChecksumsCommand),
                Separator,
                new(Tr.Get("menu.file.createSha256"), vm.CreateChecksumFileCommand),
                new(Tr.Get("menu.file.checkFiles"), vm.CheckChecksumFileCommand),
            ]),
            new(Tr.Get("menu.file.closeArchive"), vm.CloseCommand, Gesture: new KeyGesture(Key.W, command)),
        ];
        List<Item> archive =
        [
            new(Tr.Get("common.actions.extractAsk"), vm.ExtractHereCommand, Gesture: new KeyGesture(Key.E, command)),
            new(Tr.Get("common.actions.test"), vm.TestHereCommand, Gesture: new KeyGesture(Key.T, command)),
            new(Tr.Get("common.actions.preview"), vm.PreviewCommand),
            new(Tr.Get("menu.archive.openInDefaultApp"), vm.OpenInDefaultAppCommand),
            new(Tr.Get("common.actions.analyze"), vm.AnalyzeCommand, Gesture: new KeyGesture(Key.L, command)),
            new(Tr.Get("common.actions.properties"), vm.ShowPropertiesCommand),
            Separator,
            new(Tr.Get("menu.archive.addFiles"), vm.AddFilesCommand, Gesture: new KeyGesture(Key.A, commandShift)),
            new(Tr.Get("menu.archive.addFolders"), vm.AddFoldersCommand),
            Separator,
            new(Tr.Get("common.actions.convert"), vm.ConvertCommand),
            new(Tr.Get("common.actions.rescue"), vm.RescueCommand),
            new(Tr.Get("common.actions.comment"), vm.EditCommentCommand),
        ];

        // Most of these have keys too, but only while a list has the focus: text boxes need the same keys.
        List<Item> edit =
        [
            new(Tr.Get("menu.edit.find"), new RelayCommand(_window.FocusSearch), Gesture: new KeyGesture(Key.F, command)),
            new(Tr.Get("menu.edit.selectAll"), new RelayCommand(_window.SelectAll)),
            new(Tr.Get("common.actions.copy"), vm.CopyCommand),
            new(Tr.Get("common.actions.paste"), vm.PasteCommand),
            new(Tr.Get("menu.edit.copyPath"), vm.CopyPathCommand),
            Separator,
            new(Tr.Get("common.actions.renameAsk"), vm.RenameCommand),
            new(Tr.Get("common.actions.deleteAsk"), vm.DeleteCommand),
        ];
        List<Item> view =
        [
            new(Tr.Get("menu.view.details"), vm.ToggleDetailsCommand, Gesture: new KeyGesture(Key.I, command), IsChecked: settings.ShowDetails),
            new(Tr.Get("menu.view.places"), vm.TogglePlacesCommand, IsChecked: settings.ShowPlaces),
            new(Tr.Get("menu.view.statusBar"), vm.ToggleStatusBarCommand, IsChecked: settings.ShowStatusBar),
            new(Tr.Get("menu.view.hiddenFiles"), vm.ToggleHiddenCommand, Gesture: new KeyGesture(Key.OemPeriod, commandShift), IsChecked: settings.ShowHidden),
            Separator,
            new(Tr.Get("menu.view.startPage"), vm.ShowStartCommand, Gesture: new KeyGesture(Key.D1, command), IsChecked: !vm.IsExplorer),
            new(Tr.Get("common.labels.explorer"), vm.ShowExplorerCommand, Gesture: new KeyGesture(Key.D2, command), IsChecked: vm.IsExplorer),
            new(Tr.Get("menu.view.goToFolder"), vm.EditAddressCommand, Gesture: new KeyGesture(Key.G, commandShift)),
            Separator,
            new(Tr.Get("menu.view.showItemsAs"), Children: [.. vm.Extensions.Views.Select(v => v.Id == "flat"
                ? new Item(v.Title, vm.ToggleFlatCommand, Gesture: new KeyGesture(Key.B, command), IsChecked: vm.CurrentView == v)
                : new Item(v.Title, vm.SetViewCommand, v, IsChecked: vm.CurrentView == v))]),
            new(Tr.Get("common.labels.columns"), Children: [.. vm.Extensions.Columns.Select(c =>
                new Item(c.Header, vm.ToggleColumnCommand, c, IsChecked: vm.IsColumnShown(c)))]),
            new(Tr.Get("menu.view.dialogControls"), Children: [.. Enum.GetValues<ControlLevel>().Select(l =>
                new Item(LevelLabel(l), vm.SetLevelCommand, l, IsChecked: settings.Level == l))]),
            Separator,
            new(Tr.Get("common.labels.theme"), Children: [.. Enum.GetValues<AppTheme>().Select(t =>
                new Item(ThemeLabel(t), vm.SetThemeCommand, t, IsChecked: settings.Theme == t))]),
            new(Tr.Get("menu.view.plugins"), vm.ShowSettingsCommand, SettingsPage.Plugins),
        ];

        List<Item> items = [new(Tr.Get("menu.file.title"), Children: file), new(Tr.Get("menu.edit.title"), Children: edit), new(Tr.Get("menu.archive.title"), Children: archive), new(Tr.Get("menu.view.title"), Children: view)];
        if (!_isSystemMenu)
        {
            // macOS has these in the application menu.
            items.AddRange(
            [
                Separator,
                new Item(Tr.Get("menu.app.settings"), vm.ShowSettingsCommand, Gesture: new KeyGesture(Key.OemComma, command)),
                new Item(Tr.Get("menu.app.about"), new AsyncRelayCommand(() => ((App)Application.Current!).ShowAboutAsync())),
                Separator,
                new Item(Tr.Get("menu.file.exit"), new RelayCommand(_window.Close)),
            ]);
        }

        return items;
    }

    /// <summary>Name of the command that shows a file in the system's file manager.</summary>
    public static string FileManagerLabel => OperatingSystem.IsMacOS() ? Tr.Get("menu.file.showInFinder")
        : OperatingSystem.IsWindows() ? Tr.Get("menu.file.showInExplorer") : Tr.Get("menu.file.showInFileManager");

    private static string LevelLabel(ControlLevel level) => level switch
    {
        ControlLevel.Simple => Tr.Get("levels.simple"),
        ControlLevel.Advanced => Tr.Get("levels.advanced"),
        _ => Tr.Get("levels.professional"),
    };

    private static string ThemeLabel(AppTheme theme) => theme switch
    {
        AppTheme.Light => Tr.Get("settings.appearance.theme.light"),
        AppTheme.Dark => Tr.Get("settings.appearance.theme.dark"),
        _ => Tr.Get("menu.view.themeSystem"),
    };

    private void FillNative(NativeMenu menu, IEnumerable<Item> items)
    {
        foreach (Item item in items)
        {
            if (item == Separator)
            {
                menu.Add(new NativeMenuItemSeparator());
                continue;
            }

            var native = new NativeMenuItem(item.Header)
            {
                Command = item.Command is null ? null : new DialogGuard(_window, item.Command),
                CommandParameter = item.Parameter,
                Gesture = item.Gesture,
                IsEnabled = item.Command is not null || item.Children is not null,
            };
            if (item.IsChecked is { } isChecked)
            {
                native.ToggleType = MenuItemToggleType.CheckBox;
                native.IsChecked = isChecked;
            }

            if (item.Children is not null)
            {
                native.Menu = [];
                FillNative(native.Menu, item.Children);
            }

            menu.Add(native);
        }
    }

    private Control ToMenuItem(Item item)
    {
        if (item == Separator)
        {
            return new Separator();
        }

        MenuItem control = Create(item);
        if (item.IsChecked is not null)
        {
            // An item ticks itself when it is clicked, also if that changes nothing, such as for the view that is shown already.
            control.Click += (_, _) => Dispatcher.UIThread.Post(Rebuild);
        }

        return control;
    }

    private MenuItem Create(Item item) => new()
    {
        Header = item.Header,
        Command = item.Command,
        CommandParameter = item.Parameter,
        InputGesture = item.Gesture,
        IsEnabled = item.Command is not null || item.Children is not null,
        ToggleType = item.IsChecked is null ? MenuItemToggleType.None : MenuItemToggleType.CheckBox,
        IsChecked = item.IsChecked ?? false,
        ItemsSource = item.Children?.Select(ToMenuItem).ToList(),
    };

    private sealed record Item(string Header, ICommand? Command = null, object? Parameter = null, KeyGesture? Gesture = null,
        bool? IsChecked = null, IReadOnlyList<Item>? Children = null)
    {
        public IEnumerable<Item> SelfAndChildren() => [this, .. (Children ?? []).SelectMany(c => c.SelfAndChildren())];
    }

    /// <summary>The system menu bar stays active while a dialog is open. This brings the dialog forward instead.</summary>
    private sealed class DialogGuard(Window window, ICommand command) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => command.CanExecuteChanged += value;
            remove => command.CanExecuteChanged -= value;
        }

        public bool CanExecute(object? parameter) => command.CanExecute(parameter);

        public void Execute(object? parameter)
        {
            if (window.OwnedWindows.LastOrDefault(w => w is not ProgressWindow) is { } dialog)
            {
                dialog.Activate();
            }
            else
            {
                command.Execute(parameter);
            }
        }
    }
}