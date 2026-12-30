using System.Reflection;

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

using SevenZip.App.Plugins;
using SevenZip.App.Services;
using SevenZip.App.ViewModels;
using SevenZip.App.Views;
using SevenZip.Engine;

namespace SevenZip.App;

/// <summary>The application. Opens archives given on the command line or by the system ("Open with", Dock drops).</summary>
public sealed class App : Application
{
    private MainWindowViewModel? _viewModel;
    private DialogService? _dialogs;
    private bool _isWindowOpen;
    private string? _pendingPath;

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = new AppSettings(AppSettings.DefaultPath);
            ApplyTheme(settings);
            settings.PropertyChanged += (_, _) => ApplyTheme(settings);
            var window = new MainWindow();
            var plugins = PluginHost.Load(Path.GetDirectoryName(AppSettings.DefaultPath)!);
            _dialogs = new DialogService(window, settings, plugins);
            _viewModel = new MainWindowViewModel(_dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()),
                new StartPageViewModel(new RecentFiles(RecentFiles.DefaultPath), settings), settings, plugins.Extensions);
            window.DataContext = _viewModel;
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => _viewModel.Dispose();
            _pendingPath = desktop.Args is [var path, ..] ? Path.GetFullPath(path) : null;
            window.Opened += async (_, _) =>
            {
                _isWindowOpen = true;
                await OpenPendingAsync();
            };

            // macOS sends files as events, not as arguments, and may do so before the window exists.
            if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
            {
                activation.Activated += async (_, e) =>
                {
                    if (e is FileActivatedEventArgs { Files: [var file, ..] } && file.TryGetLocalPath() is { } opened)
                    {
                        _pendingPath = opened;
                        window.Activate();
                        await OpenPendingAsync();
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ApplyTheme(AppSettings settings) => RequestedThemeVariant = settings.Theme switch
    {
        AppTheme.Light => ThemeVariant.Light,
        AppTheme.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>Shows the About box. Also called by the in-window menu.</summary>
    internal async Task ShowAboutAsync()
    {
        if (_dialogs is null || !_isWindowOpen)
        {
            return;
        }

        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
        await _dialogs.ShowMessageAsync(
            "About PituZip",
            $"""
            PituZip {version}
            Free software under the GNU LGPL, version 2.1 or later. Source: github.com/rasyidf/pituzip

            Uses the 7-Zip library, copyright © Igor Pavlov, under the GNU LGPL with the unRAR restriction for RAR code. Source: www.7-zip.org. PituZip is not affiliated with 7-Zip.

            Full licence texts are in the {(OperatingSystem.IsMacOS() ? "app's Contents/Resources/licenses" : "licenses")} folder.
            """);
    }

    private async Task OpenPendingAsync()
    {
        if (_isWindowOpen && _pendingPath is { } path)
        {
            _pendingPath = null;
            await _viewModel!.OpenPathAsync(path);
        }
    }

    private async void OnAboutClick(object? sender, EventArgs e) => await ShowAboutAsync();
}