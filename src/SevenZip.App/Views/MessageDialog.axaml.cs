using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SevenZip.App.Views;

/// <summary>Shows a message with an optional list of details.</summary>
public sealed partial class MessageDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public MessageDialog() : this(string.Empty, string.Empty, []) { }

    /// <summary>Creates the dialog.</summary>
    public MessageDialog(string title, string message, IReadOnlyList<string> details)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        DetailList.ItemsSource = details;
        DetailList.IsVisible = details.Count > 0;
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}