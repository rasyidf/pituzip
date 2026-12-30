using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.Plugins;
using SevenZip.App.Services;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Views;

/// <summary>All remembered choices, in pages. Every change applies and is stored at once.</summary>
public sealed partial class SettingsDialog : Window
{
    private readonly AppSettings? _settings;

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
    public SettingsDialog(AppSettings settings, PluginHost plugins, IDialogService dialogs, SettingsPage page) : this()
    {
        _settings = settings;
        DataContext = settings;
        ExtensionRegistry extensions = plugins.Extensions;

        Connect(StartupBox, Enum.GetValues<StartupView>(), settings.Startup, v => settings.Startup = v);
        Connect(ThemeBox, Enum.GetValues<AppTheme>(), settings.Theme, v => settings.Theme = v);
        Connect(StrengthBox, Enum.GetValues<CompressionStrength>(), settings.Strength, v => settings.Strength = v);
        Connect(PathsBox, [PathMode.Full, PathMode.Relative, PathMode.None], settings.ExtractPaths, v => settings.ExtractPaths = v);
        LevelBox.Level = settings.Level;
        LevelBox.LevelChanged += (_, _) => settings.Level = LevelBox.Level;

        // Both may name something of a plugin that is gone. The first one is used then.
        ViewBox.ItemsSource = extensions.Views.Select(v => v.Title).ToList();
        Connect(ViewBox, [.. extensions.Views.Select(v => v.Id)], settings.View, v => settings.View = v);
        FormatBox.ItemsSource = extensions.Formats.Select(f => f.Name).ToList();
        Connect(FormatBox, [.. extensions.Formats.Select(f => f.Id)], settings.Format, v => settings.Format = v);

        foreach (ListColumn column in extensions.Columns)
        {
            var box = new CheckBox { Content = column.Header, IsChecked = settings.IsColumnShown(column) };
            box.IsCheckedChanged += (_, _) => settings.ShowColumn(extensions.Columns, column, box.IsChecked == true);
            ColumnList.Children.Add(box);
        }

        NoPresetsText.IsVisible = settings.Presets.Count == 0;
        PluginView.Show(plugins, dialogs);
        PageList.SelectedIndex = (int)page;
    }

    /// <summary>Shows a value in a box, and stores what the user chooses.</summary>
    private static void Connect<T>(ComboBox box, T[] values, T current, Action<T> store)
    {
        box.SelectedIndex = Math.Max(0, Array.IndexOf(values, current));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
            {
                store(values[box.SelectedIndex]);
            }
        };
    }

    private void ShowPage()
    {
        foreach ((int index, Control page) in Pages.Children.Index())
        {
            page.IsVisible = index == PageList.SelectedIndex;
        }
    }

    private void OnRemovePreset(object? sender, RoutedEventArgs e)
    {
        if (_settings is not null && (sender as Control)?.DataContext is CompressPreset preset)
        {
            _settings.Presets = [.. _settings.Presets.Where(p => p != preset)];
            NoPresetsText.IsVisible = _settings.Presets.Count == 0;
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}