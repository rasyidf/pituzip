using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

using PituZip.App.Models;

namespace PituZip.App.Views;

/// <summary>Sidebar with the details of what is selected.</summary>
public sealed partial class DetailsPane : UserControl
{
    /// <summary>Creates the sidebar. Its data context is an <see cref="ItemDetails"/>.</summary>
    public DetailsPane() => InitializeComponent();

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: DetailRow row } && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(row.Value);
        }
    }
}