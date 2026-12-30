using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.Plugins;
using SevenZip.App.Services;

namespace SevenZip.App.Views;

/// <summary>The table of presets in a window of its own.</summary>
public sealed partial class PresetsDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public PresetsDialog() => InitializeComponent();

    /// <summary>Creates the dialog.</summary>
    /// <param name="settings">Has the presets.</param>
    /// <param name="extensions">Has the formats.</param>
    public PresetsDialog(AppSettings settings, ExtensionRegistry extensions) : this() => Presets.Show(settings, extensions);

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}