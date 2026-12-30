using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SevenZip.App.Views;

/// <summary>Asks a yes or no question. Closes with true only if the action was chosen.</summary>
public sealed partial class ConfirmDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public ConfirmDialog() : this(string.Empty, string.Empty, "OK") { }

    /// <summary>Creates the dialog; <paramref name="action"/> labels the confirming button.</summary>
    public ConfirmDialog(string title, string message, string action)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ActionButton.Content = action;
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}