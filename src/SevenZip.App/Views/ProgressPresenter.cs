using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;

using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>Shows the progress window and the icon in the menu bar while work runs, and hides the app if the user wants that.</summary>
public sealed class ProgressPresenter
{
    private readonly Window _main;
    private readonly MainWindowViewModel _viewModel;
    private readonly ProgressViewModel _progress;
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _summary = new() { IsEnabled = false };
    private readonly NativeMenuItem _toggle = new();
    private readonly NativeMenuItem _cancel = new("Cancel");
    private ProgressWindow? _window;
    private int _step = -1;

    /// <summary>Starts to follow the work of the app.</summary>
    /// <param name="main">The main window.</param>
    /// <param name="viewModel">Its view model.</param>
    public ProgressPresenter(Window main, MainWindowViewModel viewModel)
    {
        _main = main;
        _viewModel = viewModel;
        _progress = viewModel.Progress;
        _toggle.Click += (_, _) => Toggle();
        _cancel.Click += (_, _) => viewModel.CancelCommand.Execute(null);
        _icon = new TrayIcon { IsVisible = false, Menu = [_summary, new NativeMenuItemSeparator(), _toggle, _cancel] };
        MacOSProperties.SetIsTemplateIcon(_icon, true);

        // Where the menu does not open with a plain click, that brings the app back.
        _icon.Clicked += (_, _) => _progress.IsInBackground = false;
        if (Application.Current is { } app)
        {
            TrayIcon.SetIcons(app, [_icon]);
        }

        _progress.PropertyChanged += OnProgressChanged;

        // A question, or a click in the Dock or taskbar, can bring the window back too.
        main.Opened += (_, _) => _progress.IsInBackground = false;
        main.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Controls.Window.WindowStateProperty && main.WindowState != WindowState.Minimized)
            {
                _progress.IsInBackground = false;
            }
        };
    }

    /// <summary>The progress window, if it is open.</summary>
    internal ProgressWindow? Window => _window;

    /// <summary>The icon in the menu bar.</summary>
    internal TrayIcon Icon => _icon;

    /// <summary>Makes sure the user can see a window, before a question or after a click on the app.</summary>
    /// <param name="window">The window to show.</param>
    public static void BringBack(Window window)
    {
        bool wasAway = !window.IsVisible || window.WindowState == WindowState.Minimized;
        if (!window.IsVisible)
        {
            window.Show();
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        if (wasAway)
        {
            window.Activate();
        }
    }

    private void OnProgressChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ProgressViewModel.IsInBackground):
                ShowOrHideApp();
                break;
            case nameof(ProgressViewModel.IsWindowOpen):
                ShowOrHideWindow();
                break;
            case nameof(ProgressViewModel.IsLong):
            case nameof(ProgressViewModel.Summary):
                UpdateIcon();
                break;
        }
    }

    private void ShowOrHideApp()
    {
        if (_progress.IsInBackground)
        {
            CloseWindow();

            // Not every Linux desktop shows icons, and without one a hidden window could not be brought back.
            if (OperatingSystem.IsLinux())
            {
                _main.WindowState = WindowState.Minimized;
            }
            else
            {
                _main.Hide();
            }
        }
        else if (_progress.IsActive)
        {
            BringBack(_main);
            ShowOrHideWindow();
        }
        else
        {
            ReturnQuietly();
        }

        UpdateIcon();
    }

    /// <summary>Shows the main window after the work is done, without taking the keyboard from what the user does.</summary>
    private void ReturnQuietly()
    {
        if (!_main.IsVisible)
        {
            _main.ShowActivated = false;
            _main.Show();
            _main.ShowActivated = true;
        }
    }

    private void ShowOrHideWindow()
    {
        if (!_progress.IsWindowOpen || _progress.IsInBackground || !_main.IsVisible)
        {
            CloseWindow();
        }
        else if (_window is null)
        {
            _window = new ProgressWindow { DataContext = _viewModel, ShowActivated = _main.IsActive };
            _window.Closed += (_, _) =>
            {
                // Closed by the user, not from here.
                if (_window is not null)
                {
                    _window = null;
                    _progress.IsWindowOpen = false;
                }
            };
            _window.Show(_main);
        }
        else
        {
            _window.Activate();
        }
    }

    private void CloseWindow()
    {
        ProgressWindow? window = _window;
        _window = null;
        window?.Close();
    }

    private void Toggle() => _progress.IsInBackground = !_progress.IsInBackground;

    private void UpdateIcon()
    {
        if (!_progress.IsLong)
        {
            _icon.IsVisible = false;
            return;
        }

        int step = ProgressIcon.StepOf(_progress.TotalPercent);
        if (step != _step)
        {
            _step = step;
            _icon.Icon = ProgressIcon.Create(step);
        }

        _summary.Header = _progress.Summary;
        _icon.ToolTipText = $"PituZip: {_progress.Summary}";
        _toggle.Header = _progress.IsInBackground ? "Show PituZip" : "Run in background";
        _icon.IsVisible = true;
    }
}