using Avalonia.Controls;
using Avalonia.Interactivity;

using PituZip.Engine;

namespace PituZip.App.Views;

/// <summary>Asks for the comment of an archive. Closes with the text, which can be empty, or null when cancelled.</summary>
public sealed partial class CommentDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public CommentDialog() : this(string.Empty) { }

    /// <summary>Creates the dialog.</summary>
    /// <param name="current">The comment to start with.</param>
    public CommentDialog(string current)
    {
        InitializeComponent();
        CommentBox.Text = current;
        SaveButton.IsEnabled = false;
        CommentBox.TextChanged += (_, _) =>
        {
            string text = CommentBox.Text ?? string.Empty;
            Problem.Text = ZipComment.Check(text);
            Problem.IsVisible = Problem.Text is not null;
            SaveButton.IsEnabled = !Problem.IsVisible && text != current;
        };
        Opened += (_, _) => CommentBox.Focus();
    }

    private void OnSave(object? sender, RoutedEventArgs e) => Close(CommentBox.Text ?? string.Empty);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}