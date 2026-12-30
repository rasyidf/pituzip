using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SevenZip.App.Views;

/// <summary>Asks for a name. Closes with the name, or null when cancelled.</summary>
public sealed partial class RenameDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public RenameDialog() : this(string.Empty) { }

    /// <summary>Creates the dialog.</summary>
    /// <param name="currentName">The name to start with.</param>
    /// <param name="title">Title of the window, if it is not about renaming.</param>
    /// <param name="action">Label of the button, if it does something else.</param>
    public RenameDialog(string currentName, string? title = null, string? action = null)
    {
        InitializeComponent();
        Title = title ?? Tr.Get("common.actions.rename");
        OkButton.Content = action ?? Tr.Get("common.actions.rename");
        OkButton.IsEnabled = IsValid(currentName);
        NameBox.Text = currentName;
        NameBox.TextChanged += (_, _) =>
        {
            OkButton.IsEnabled = IsValid(NameBox.Text);
            Problem.IsVisible = !OkButton.IsEnabled;
        };
        Opened += (_, _) =>
        {
            // Select the name without its extension, which is what usually changes. The caret goes
            // first, because moving it clears the selection.
            int length = Path.GetFileNameWithoutExtension(currentName).Length;
            NameBox.Focus();
            NameBox.CaretIndex = length;
            NameBox.SelectionStart = 0;
            NameBox.SelectionEnd = length;
        };
    }

    private static bool IsValid(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name is not ("." or "..") && name.IndexOfAny(['/', '\\']) < 0;

    private void OnOk(object? sender, RoutedEventArgs e) => Close(NameBox.Text);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}