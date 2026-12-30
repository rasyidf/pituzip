using System.Reflection;

using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.Services;

namespace SevenZip.App.Views;

/// <summary>The settings page with the version, the licences and the user's data.</summary>
public sealed partial class AboutPage : UserControl
{
    private AppSettings? _settings;
    private IDialogService? _dialogs;

    /// <summary>Creates the page. <see cref="Show"/> connects its buttons.</summary>
    public AboutPage()
    {
        InitializeComponent();
        NameText.Text = Title;
        AboutText.Text = Text;
    }

    /// <summary>Name and version of the app.</summary>
    internal static string Title => $"PituZip {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";

    /// <summary>What the licences ask to say.</summary>
    internal static string Text { get; } =
        $"""
        Free for noncommercial use, under the PolyForm Noncommercial License 1.0.0. Commercial use needs a licence: rasyid.dev. Source: github.com/rasyidf/pituzip

        Uses the 7-Zip library, copyright © Igor Pavlov, under the GNU LGPL with the unRAR restriction for RAR code. Source: www.7-zip.org. PituZip is not affiliated with 7-Zip.

        Full licence texts are in the {(OperatingSystem.IsMacOS() ? "app's Contents/Resources/licenses" : "licenses")} folder.
        """;

    /// <summary>Sets what the buttons work on.</summary>
    /// <param name="settings">The settings to reset.</param>
    /// <param name="dialogs">Opens the folder, and asks before a reset.</param>
    internal void Show(AppSettings settings, IDialogService dialogs)
    {
        _settings = settings;
        _dialogs = dialogs;
    }

    private async void OnLink(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string address } && TopLevel.GetTopLevel(this) is { } top)
        {
            await top.Launcher.LaunchUriAsync(new Uri(address));
        }
    }

    private async void OnOpenFolder(object? sender, RoutedEventArgs e)
    {
        if (_dialogs is not null)
        {
            string folder = Path.GetDirectoryName(AppSettings.DefaultPath)!;
            Directory.CreateDirectory(folder);
            await _dialogs.OpenFolderAsync(folder);
        }
    }

    private async void OnReset(object? sender, RoutedEventArgs e)
    {
        if (_dialogs is not null && await _dialogs.ConfirmAsync("Reset settings",
            "All settings go back to their defaults. Presets, plugins and saved passwords stay. This cannot be undone.", "Reset"))
        {
            _settings!.Reset();
        }
    }
}