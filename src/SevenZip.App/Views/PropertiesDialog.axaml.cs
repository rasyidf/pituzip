using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

using SevenZip.App.Models;

namespace SevenZip.App.Views;

/// <summary>Shows everything about an item, an archive or a selection.</summary>
public sealed partial class PropertiesDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public PropertiesDialog() : this(new ItemProperties(string.Empty, string.Empty, FileKinds.Of(string.Empty), [])) { }

    /// <summary>Creates the dialog.</summary>
    public PropertiesDialog(ItemProperties properties)
    {
        InitializeComponent();
        DataContext = properties;
    }

    private async void OnCopy(object? sender, RoutedEventArgs e) =>
        await (Clipboard?.SetTextAsync(((ItemProperties)DataContext!).Text) ?? Task.CompletedTask);

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}