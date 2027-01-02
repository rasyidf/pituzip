using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Interactivity;

using PituZip.App.Services;
using PituZip.App.ViewModels;

namespace PituZip.App.Views;

/// <summary>Shows how far the current file and the whole work are, and then the result if the user wants that. Closing it does not stop the work.</summary>
public sealed partial class ProgressWindow : Window
{
    private MainWindowViewModel? _viewModel;

    /// <summary>Creates the window. Its data context is that of the main window.</summary>
    public ProgressWindow() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Disconnect();
        _viewModel = DataContext as MainWindowViewModel;
        _viewModel?.Settings.PropertyChanged += OnChanged;
        _viewModel?.Progress.PropertyChanged += OnChanged;
        Update();
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        // The view model lives longer than this window.
        Disconnect();
        base.OnClosed(e);
    }

    private void Disconnect()
    {
        _viewModel?.Settings.PropertyChanged -= OnChanged;
        _viewModel?.Progress.PropertyChanged -= OnChanged;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.CompactProgress) or nameof(ProgressViewModel.IsDone))
        {
            Update();
        }
    }

    private void Update()
    {
        bool isCompact = _viewModel?.Settings.CompactProgress == true;
        bool isDone = _viewModel?.Progress.IsDone == true;
        FileRow.IsVisible = !isCompact && !isDone;
        Numbers.IsVisible = !isCompact && !isDone;
        Options.IsVisible = !isCompact || isDone;
        SpeedRow.IsVisible = !isDone;
        CompactButton.Content = isCompact ? Tr.Get("progress.buttons.more") : Tr.Get("progress.buttons.less");
    }

    private void OnCompact(object? sender, RoutedEventArgs e) => _viewModel?.Settings.CompactProgress = !_viewModel.Settings.CompactProgress;

    private void OnFullSpeed(object? sender, RoutedEventArgs e) => _viewModel?.Progress.IsGentle = false;

    private void OnGentle(object? sender, RoutedEventArgs e) => _viewModel?.Progress.IsGentle = true;

    private void OnBackground(object? sender, RoutedEventArgs e) => _viewModel?.Progress.IsInBackground = true;

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}