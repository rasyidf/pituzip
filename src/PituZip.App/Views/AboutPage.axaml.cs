using System.Reflection;

using Avalonia.Controls;
using Avalonia.Interactivity;

using PituZip.App.Services;

namespace PituZip.App.Views;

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
        CopyrightText.Text = Copyright;
        AboutText.Text = Text;
    }

    /// <summary>Name and version of the app.</summary>
    internal static string Title => $"PituZip {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";

    /// <summary>Who made the app. Names are the same in every language.</summary>
    internal const string Copyright = "Copyright © 2026 Muhammad Fahmi Rasyid (rasyidf), BWDX Studio";

    /// <summary>What the licences ask to say.</summary>
    internal static string Text { get; } =
        string.Join("\n\n",
            Tr.Get("settings.about.licence",
                "rasyid.dev", "github.com/rasyidf/pituzip"),
            Tr.Get("settings.about.sevenZip",
                "www.7-zip.org"),
            Tr.Get("settings.about.licenceTexts", OperatingSystem.IsMacOS() ? "Contents/Resources/licenses" : "licenses"));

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
        if (_dialogs is not null && await _dialogs.ConfirmAsync(Tr.Get("dialogs.resetSettings.title"),
            Tr.Get("dialogs.resetSettings.message"), Tr.Get("dialogs.resetSettings.button")))
        {
            _settings!.Reset();
        }
    }
}