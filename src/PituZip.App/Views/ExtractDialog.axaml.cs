using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Views;

/// <summary>Asks where to extract. Closes with an <see cref="ExtractRequest"/>, or null when cancelled.</summary>
/// <remarks>Only what is visible counts: a setting that the level hides has its default value in the result.</remarks>
public sealed partial class ExtractDialog : Window
{
    // Same order as the items of OverwriteBox and PathsBox.
    private static readonly OverwriteMode[] Modes =
        [OverwriteMode.Skip, OverwriteMode.Overwrite, OverwriteMode.Rename, OverwriteMode.RenameExisting, OverwriteMode.Ask];

    private static readonly PathMode[] PathModes = [PathMode.Full, PathMode.Relative, PathMode.None];

    private readonly AppSettings? _settings;
    private readonly bool _needsPassword;

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public ExtractDialog() : this(string.Empty, Tr.Get("dialogs.extract.everything"), null) { }

    /// <summary>Creates the dialog. Choices are taken from the settings and stored there.</summary>
    /// <param name="suggestedDestination">Suggested folder.</param>
    /// <param name="itemsText">What will be extracted.</param>
    /// <param name="settings">The remembered choices.</param>
    /// <param name="needsPassword">Offer to enter the password here.</param>
    /// <param name="fromLink">The archive is on a server, so it cannot go to the trash.</param>
    public ExtractDialog(string suggestedDestination, string itemsText, AppSettings? settings, bool needsPassword = false, bool fromLink = false)
    {
        InitializeComponent();
        _settings = settings;
        _needsPassword = needsPassword;
        if (settings is not null)
        {
            LevelBox.Level = settings.Level;
            OpenFolderBox.IsChecked = settings.OpenAfterExtract;
            TrashBox.IsChecked = settings.TrashArchives == TrashMode.Always;
            OverwriteBox.SelectedIndex = Array.IndexOf(Modes, settings.Overwrite);
            PathsBox.SelectedIndex = Array.IndexOf(PathModes, settings.ExtractPaths);
            DuplicateRootBox.IsChecked = settings.AvoidDuplicateRoot;
        }

        if (fromLink)
        {
            TrashBox.IsChecked = false;
            TrashBox.IsEnabled = false;
            ToolTip.SetTip(TrashBox, Tr.Get("ribbon.tips.notForLinks"));
        }

        Prompt.Text = Tr.Get("dialogs.extract.heading", itemsText);
        DestinationBox.TextChanged += (_, _) => UpdateButton();
        DestinationBox.Text = suggestedDestination;
        PathsBox.SelectionChanged += (_, _) => UpdateFields();
        LevelBox.LevelChanged += (_, _) =>
        {
            if (_settings is not null)
            {
                _settings.Level = LevelBox.Level;
            }

            UpdateFields();
        };
        UpdateFields();
        UpdateButton();
    }

    private void UpdateFields()
    {
        bool advanced = LevelBox.Level >= ControlLevel.Advanced;
        PathsField.IsVisible = advanced;
        PasswordField.IsVisible = advanced && _needsPassword;
        IncludeField.IsVisible = LevelBox.Level == ControlLevel.Professional;
        ExcludeField.IsVisible = IncludeField.IsVisible;
        FilesHeader.IsVisible = advanced;
        OptionsHeader.IsVisible = advanced;
        LevelSwitch.Resize(this, LevelBox.Level);
        Fields.Columns = PasswordFields.Columns = OptionFields.Columns = LevelSwitch.Columns(LevelBox.Level);
        DuplicateRootBox.IsVisible = advanced;
        DuplicateRootBox.IsEnabled = PathModes[PathsBox.SelectedIndex] == PathMode.Full;
    }

    // A relative path would land in the app's working folder, which the user cannot see.
    private void UpdateButton() => ExtractButton.IsEnabled = Path.IsPathFullyQualified(DestinationBox.Text ?? string.Empty);

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = Tr.Get("extracting.to"), AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            DestinationBox.Text = path;
        }
    }

    private void OnExtract(object? sender, RoutedEventArgs e)
    {
        bool openFolder = OpenFolderBox.IsChecked == true;
        bool advanced = LevelBox.Level >= ControlLevel.Advanced;
        if (_settings is not null)
        {
            _settings.OpenAfterExtract = openFolder;
            if (advanced)
            {
                _settings.ExtractPaths = PathModes[PathsBox.SelectedIndex];
                _settings.AvoidDuplicateRoot = DuplicateRootBox.IsChecked == true;
            }
        }

        Close(new ExtractRequest(DestinationBox.Text!, Modes[OverwriteBox.SelectedIndex])
        {
            OpenFolder = openFolder,
            TrashArchive = TrashBox.IsChecked == true ? TrashMode.Always : _settings?.TrashArchives == TrashMode.Ask ? TrashMode.Ask : TrashMode.Never,
            Paths = advanced ? PathModes[PathsBox.SelectedIndex] : PathMode.Full,
            AvoidDuplicateRoot = advanced && DuplicateRootBox is { IsEnabled: true, IsChecked: true },
            Password = PasswordField.IsVisible && !string.IsNullOrEmpty(PasswordBox.Text) ? PasswordBox.Text : null,
            Include = IncludeField.IsVisible ? IncludeBox.Text ?? string.Empty : string.Empty,
            Exclude = ExcludeField.IsVisible ? ExcludeBox.Text ?? string.Empty : string.Empty,
        });
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}