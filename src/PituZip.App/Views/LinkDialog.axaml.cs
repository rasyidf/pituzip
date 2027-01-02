using Avalonia.Controls;
using Avalonia.Interactivity;

using PituZip.Links;

namespace PituZip.App.Views;

/// <summary>Asks for a link to an archive. Closes with the link, or null when cancelled.</summary>
public sealed partial class LinkDialog : Window
{
    /// <summary>Creates the dialog.</summary>
    public LinkDialog()
    {
        InitializeComponent();
        LinkBox.TextChanged += (_, _) =>
        {
            string link = (LinkBox.Text ?? string.Empty).Trim();
            OkButton.IsEnabled = LinkSource.IsLink(link) && Uri.TryCreate(link, UriKind.Absolute, out _);

            // While the user types the start of a link, it is not wrong yet.
            Problem.IsVisible = link.Length > 0 && !LinkSource.IsLink(link)
                && !"https://".StartsWith(link, StringComparison.OrdinalIgnoreCase) && !"http://".StartsWith(link, StringComparison.OrdinalIgnoreCase);
            Unprotected.IsVisible = OkButton.IsEnabled && link.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        };
        Opened += (_, _) => LinkBox.Focus();
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(LinkBox.Text!.Trim());

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}