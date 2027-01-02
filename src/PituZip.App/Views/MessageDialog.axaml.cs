using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace PituZip.App.Views;

/// <summary>Shows a message with an optional list of details.</summary>
public sealed partial class MessageDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public MessageDialog() : this(string.Empty, string.Empty, []) { }

    /// <summary>Creates the dialog.</summary>
    /// <param name="title">Title of the window.</param>
    /// <param name="message">The message.</param>
    /// <param name="details">A list below it, which can be empty.</param>
    /// <param name="action">Label of a second button, or null for none. The result is true if that one was used.</param>
    public MessageDialog(string title, string message, IReadOnlyList<string> details, string? action = null)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ActionButton.Content = action;
        ActionButton.IsVisible = action is not null;
        DetailList.ItemsSource = details;
        DetailCard.IsVisible = details.Count > 0;
        CopyButton.IsVisible = details.Count > 0;
    }

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(string.Join(Environment.NewLine, [MessageText.Text, .. DetailList.ItemsSource!.Cast<string>()]));
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(false);

    private void OnAction(object? sender, RoutedEventArgs e) => Close(true);
}