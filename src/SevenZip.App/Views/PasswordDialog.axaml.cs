using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.Services;

namespace SevenZip.App.Views;

/// <summary>Asks for a password. Closes with a <see cref="PasswordAnswer"/>, or null when cancelled.</summary>
public sealed partial class PasswordDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public PasswordDialog() : this(string.Empty, previousWasWrong: false) { }

    /// <summary>Creates the dialog for an archive.</summary>
    /// <param name="archiveName">File name of the archive.</param>
    /// <param name="previousWasWrong">Say that the last password did not work.</param>
    /// <param name="canRemember">Offer to save it.</param>
    public PasswordDialog(string archiveName, bool previousWasWrong, bool canRemember = false)
    {
        InitializeComponent();
        Prompt.Text = Tr.Get("dialogs.password.heading", archiveName);
        WrongPassword.IsVisible = previousWasWrong;
        OkButton.IsEnabled = false;
        RememberPanel.IsVisible = canRemember;
        PatternBox.Text = archiveName;
        PasswordBox.TextChanged += (_, _) => UpdateOk();
        PatternBox.TextChanged += (_, _) => UpdateOk();
        RememberBox.IsCheckedChanged += (_, _) => UpdateOk();
        Opened += (_, _) => PasswordBox.Focus();
    }

    private bool Remembers => RememberPanel.IsVisible && RememberBox.IsChecked == true;

    private void UpdateOk() =>
        OkButton.IsEnabled = !string.IsNullOrEmpty(PasswordBox.Text) && (!Remembers || !string.IsNullOrWhiteSpace(PatternBox.Text));

    private void OnOk(object? sender, RoutedEventArgs e) => Close(new PasswordAnswer(PasswordBox.Text!, Remembers ? PatternBox.Text!.Trim() : null));

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}