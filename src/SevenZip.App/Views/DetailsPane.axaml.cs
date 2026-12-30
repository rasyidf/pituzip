using Avalonia.Controls;

namespace SevenZip.App.Views;

/// <summary>Sidebar with the details of the selection. Its data context is an <see cref="Models.ItemDetails"/>.</summary>
public sealed partial class DetailsPane : UserControl
{
    /// <summary>Creates the sidebar.</summary>
    public DetailsPane() => InitializeComponent();
}