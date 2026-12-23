using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SevenZip.App.Views;

/// <summary>Asks for a password. Closes with the text, or null when cancelled.</summary>
public sealed partial class PasswordDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public PasswordDialog() : this(string.Empty, previousWasWrong: false) { }

    /// <summary>Creates the dialog for an archive.</summary>
    public PasswordDialog(string archiveName, bool previousWasWrong)
    {
        InitializeComponent();
        Prompt.Text = $"Enter the password for {archiveName}.";
        WrongPassword.IsVisible = previousWasWrong;
        OkButton.IsEnabled = false;
        PasswordBox.TextChanged += (_, _) => OkButton.IsEnabled = !string.IsNullOrEmpty(PasswordBox.Text);
        Opened += (_, _) => PasswordBox.Focus();
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(PasswordBox.Text);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}