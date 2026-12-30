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
    private IReadOnlyList<string> _pendingPaths = [];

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
            _ = new ProgressPresenter(window, _viewModel);
            desktop.Exit += (_, _) => _viewModel.Dispose();
            _pendingPaths = [.. (desktop.Args ?? []).Select(Path.GetFullPath)];
            window.Opened += async (_, _) =>
            {
                _isWindowOpen = true;
                DockIcon.Apply();
                await OpenPendingAsync();
            };

            // Copies that a crash left behind can be from encrypted archives.
            _ = Task.Run(() => TemporaryFolder.DeleteLeftovers());

            // macOS sends files as events, not as arguments, and may do so before the window exists.
            if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
            {
                activation.Activated += async (_, e) =>
                {
                    if (e is FileActivatedEventArgs files && files.Files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() is { Length: > 0 } opened)
                    {
                        _pendingPaths = opened;
                        ProgressPresenter.BringBack(window);
                        window.Activate();
                        await OpenPendingAsync();
                    }
                    else if (e.Kind == ActivationKind.Reopen && _isWindowOpen)
                    {
                        // A click on the icon in the Dock.
                        ProgressPresenter.BringBack(window);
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
        if (_isWindowOpen && _pendingPaths is { Count: > 0 } paths)
        {
            _pendingPaths = [];
            await _viewModel!.OpenPathsAsync(paths);
        }
    }

    private void OnSettingsClick(object? sender, EventArgs e)
    {
        // The menu stays active while a dialog is open.
        if (!_isWindowOpen || (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow is not { } window)
        {
            return;
        }

        if (window.OwnedWindows.LastOrDefault(w => w is not ProgressWindow) is { } dialog)
        {
            dialog.Activate();
        }
        else
        {
            _viewModel?.ShowSettingsCommand.Execute(null);
        }
    }

    private async void OnAboutClick(object? sender, EventArgs e) => await ShowAboutAsync();
}