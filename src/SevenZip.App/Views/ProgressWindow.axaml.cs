using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.ViewModels;

namespace SevenZip.App.Views;

/// <summary>Shows how far the current file and the whole work are. Closing it does not stop the work.</summary>
public sealed partial class ProgressWindow : Window
{
    /// <summary>Creates the window. Its data context is that of the main window.</summary>
    public ProgressWindow() => InitializeComponent();

    private void OnBackground(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.Progress.IsInBackground = true;
        }
    }
}