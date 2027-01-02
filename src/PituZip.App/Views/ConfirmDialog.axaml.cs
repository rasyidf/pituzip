using Avalonia.Controls;
using Avalonia.Interactivity;

namespace PituZip.App.Views;

/// <summary>Asks a yes or no question. Closes with true only if the action was chosen.</summary>
public sealed partial class ConfirmDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public ConfirmDialog() : this(string.Empty, string.Empty, "OK") { }

    /// <summary>Creates the dialog; <paramref name="action"/> labels the confirming button.</summary>
    /// <param name="title">Title of the window.</param>
    /// <param name="message">The question.</param>
    /// <param name="action">What the confirming button does, as a verb.</param>
    /// <param name="isDestructive">True if it loses something for good. The button then looks like it, and Enter cancels.</param>
    public ConfirmDialog(string title, string message, string action, bool isDestructive = false)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ActionButton.Content = action;
        ActionButton.Classes.Add(isDestructive ? "danger" : "accent");
        (isDestructive ? CancelButton : ActionButton).IsDefault = true;
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}