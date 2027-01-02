using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Interactivity;

using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.App.Services.Integration;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Views;

/// <summary>All remembered choices, in pages. Every change applies and is stored at once.</summary>
public sealed partial class SettingsDialog : Window
{
    private readonly List<Action> _refresh = [];

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public SettingsDialog()
    {
        InitializeComponent();
        PageList.SelectionChanged += (_, _) => ShowPage();
        ShowPage();
    }

    /// <summary>Creates the dialog.</summary>
    /// <param name="settings">The choices to show and change.</param>
    /// <param name="plugins">The plugins, and what they add.</param>
    /// <param name="dialogs">Used by the plugins page.</param>
    /// <param name="page">The page to start on.</param>
    /// <param name="passwords">The saved passwords, if the app can save them.</param>
    /// <param name="integration">Talks to the system; null for the usual one.</param>
    /// <param name="places">The places of the sidebar; null for those of this computer.</param>
    public SettingsDialog(AppSettings settings, PluginHost plugins, IDialogService dialogs, SettingsPage page, PasswordBook? passwords = null,
        ISystemIntegration? integration = null, PlaceBook? places = null) : this()
    {
        DataContext = settings;
        ExtensionRegistry extensions = plugins.Extensions;

        // Both may name something of a plugin that is gone. The first one is used then.
        ViewBox.ItemsSource = extensions.Views.Select(v => v.Title).ToList();
        FormatBox.ItemsSource = extensions.Formats.Select(f => f.Name).ToList();

        Connect(StartupBox, Enum.GetValues<StartupView>(), () => settings.Startup, v => settings.Startup = v);
        Connect(ThemeBox, Enum.GetValues<AppTheme>(), () => settings.Theme, v => settings.Theme = v);
        IReadOnlyList<LocalizationDictionary> languages = LocalizationService.Current.RegisteredPacks;
        LanguageBox.ItemsSource = languages.Select(l => l.NativeName).Prepend(Tr.Get("settings.appearance.sameAsSystem")).ToList();
        Connect(LanguageBox, [string.Empty, .. languages.Select(l => l.Culture.Name)], () => settings.Language, v => settings.Language = v);
        Connect(OpenFilesBox, Enum.GetValues<FileAction>(), () => settings.OpenFilesWith, v => settings.OpenFilesWith = v);
        Connect(ViewBox, [.. extensions.Views.Select(v => v.Id)], () => settings.View, v => settings.View = v);
        Connect(FormatBox, [.. extensions.Formats.Select(f => f.Id)], () => settings.Format, v => settings.Format = v);
        Connect(StrengthBox, Enum.GetValues<CompressionStrength>(), () => settings.Strength, v => settings.Strength = v);
        Connect(ExtractToBox, Enum.GetValues<ExtractTarget>(), () => settings.ExtractTo, v => settings.ExtractTo = v);
        Connect(OverwriteBox, [OverwriteMode.Skip, OverwriteMode.Overwrite, OverwriteMode.Rename, OverwriteMode.RenameExisting, OverwriteMode.Ask],
            () => settings.Overwrite, v => settings.Overwrite = v);
        Connect(TrashArchivesBox, Enum.GetValues<TrashMode>(), () => settings.TrashArchives, v => settings.TrashArchives = v);
        Connect(TrashOriginalsBox, Enum.GetValues<TrashMode>(), () => settings.TrashOriginals, v => settings.TrashOriginals = v);
        Connect(PathsBox, [PathMode.Full, PathMode.Relative, PathMode.None], () => settings.ExtractPaths, v => settings.ExtractPaths = v);
        Connect(IntegrationView.MenuBarBox, Enum.GetValues<MenuBarIcon>(), () => settings.MenuBarIcon, v => settings.MenuBarIcon = v);
        _refresh.Add(() => LevelBox.Level = settings.Level);
        LevelBox.LevelChanged += (_, _) => settings.Level = LevelBox.Level;
        foreach (ListColumn column in extensions.Columns)
        {
            var box = new CheckBox { Content = column.Header };
            _refresh.Add(() => box.IsChecked = settings.IsColumnShown(column));
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked is { } show && show != settings.IsColumnShown(column))
                {
                    settings.ShowColumn(extensions.Columns, column, show);
                }
            };
            ColumnList.Children.Add(box);
        }

        PlaceView.Show(places ?? new PlaceBook(settings, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), dialogs);
        _refresh.Add(PlaceView.Refresh);

        // A reset, or the menu, can change them while the dialog is open.
        _refresh.ForEach(r => r());
        void OnChanged(object? sender, PropertyChangedEventArgs e) => _refresh.ForEach(r => r());
        settings.PropertyChanged += OnChanged;
        Closed += (_, _) => settings.PropertyChanged -= OnChanged;

        IntegrationView.Show(settings, integration ?? SystemIntegration.Create());
        AboutView.Show(settings, dialogs);
        PresetList.Show(settings, extensions);
        PluginView.Show(plugins, dialogs);
        if (passwords is not null)
        {
            PasswordView.Show(passwords, dialogs);
        }

        PageList.SelectedIndex = (int)page;
    }

    /// <summary>Shows a value in a box, and stores what the user chooses.</summary>
    private void Connect<T>(ComboBox box, T[] values, Func<T> current, Action<T> store)
    {
        _refresh.Add(Refresh);
        Refresh();
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
            {
                store(values[box.SelectedIndex]);
            }
        };

        void Refresh() => box.SelectedIndex = Math.Max(0, Array.IndexOf(values, current()));
    }

    private void ShowPage()
    {
        foreach ((int index, Control page) in Pages.Children.Index())
        {
            page.IsVisible = index == PageList.SelectedIndex;
        }

        // Only now, because the system may ask the user to allow it.
        if (PasswordScroll.IsVisible)
        {
            PasswordView.Load();
        }

        if (IntegrationScroll.IsVisible)
        {
            _ = IntegrationView.LoadAsync();
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}