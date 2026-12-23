using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.Views;

/// <summary>Asks where to extract. Closes with an <see cref="ExtractRequest"/>, or null when cancelled.</summary>
public sealed partial class ExtractDialog : Window
{
    // Same order as the items of OverwriteBox.
    private static readonly OverwriteMode[] Modes = [OverwriteMode.Skip, OverwriteMode.Overwrite, OverwriteMode.Rename];

    private readonly AppSettings? _settings;

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public ExtractDialog() : this(string.Empty, "everything", null) { }

    /// <summary>Creates the dialog with a suggested folder. Choices are taken from the settings and stored there.</summary>
    public ExtractDialog(string suggestedDestination, string itemsText, AppSettings? settings)
    {
        InitializeComponent();
        _settings = settings;
        OpenFolderBox.IsChecked = settings?.OpenAfterExtract;
        Prompt.Text = $"Extract {itemsText} to:";
        DestinationBox.TextChanged += (_, _) => UpdateButton();
        DestinationBox.Text = suggestedDestination;
        UpdateButton();
    }

    // A relative path would land in the app's working folder, which the user cannot see.
    private void UpdateButton() => ExtractButton.IsEnabled = Path.IsPathFullyQualified(DestinationBox.Text ?? string.Empty);

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "Extract to", AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            DestinationBox.Text = path;
        }
    }

    private void OnExtract(object? sender, RoutedEventArgs e)
    {
        bool openFolder = OpenFolderBox.IsChecked == true;
        if (_settings is not null)
        {
            _settings.OpenAfterExtract = openFolder;
        }

        Close(new ExtractRequest(DestinationBox.Text!, Modes[OverwriteBox.SelectedIndex]) { OpenFolder = openFolder });
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}