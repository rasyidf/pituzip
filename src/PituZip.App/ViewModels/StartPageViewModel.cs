using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Engine;

namespace PituZip.App.ViewModels;

/// <summary>Folders and files on disk, common places and recent archives, for the start page and the explorer.</summary>
public sealed partial class StartPageViewModel : ObservableObject
{
    private readonly RecentFiles _recentFiles;
    private readonly AppSettings _settings;
    private readonly string _home;
    private readonly PlaceBook _places;
    private TaskCompletionSource? _latestLoad;

    /// <summary>Creates the page. It is empty until <see cref="RefreshAsync"/> runs.</summary>
    /// <param name="recentFiles">The stored list of recent archives.</param>
    /// <param name="settings">Tells whether to show hidden files.</param>
    /// <param name="homeFolder">Folder to start in; the user's home folder by default.</param>
    /// <param name="places">The places of the sidebar; null for those of this computer.</param>
    public StartPageViewModel(RecentFiles recentFiles, AppSettings settings, string? homeFolder = null, PlaceBook? places = null)
    {
        _recentFiles = recentFiles;
        _settings = settings;
        _home = homeFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        CurrentPath = _home;
        _places = places ?? new PlaceBook(settings, _home);
        Places = _places.Shown;
        SelectedPlace = Places.FirstOrDefault(p => p.Path == _home);
        ShowRecent();
        settings.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.ShowHidden))
            {
                await RefreshAsync();
            }
            else if (e.PropertyName == nameof(AppSettings.RememberRecent) && !settings.RememberRecent)
            {
                ClearRecent();
            }
            else if (e.PropertyName is nameof(AppSettings.HiddenPlaces) or nameof(AppSettings.AddedPlaces) or nameof(AppSettings.PlaceOrder))
            {
                ShowPlaces();
            }
        };
    }

    /// <summary>Extensions of the encryptions the app knows; files with them are marked as archives.</summary>
    internal IReadOnlyList<string> EncryptionExtensions { get; set; } = [];

    /// <summary>The user's home folder.</summary>
    internal string HomeFolder => _home;

    /// <summary>Common folders for the sidebar, without those that the user hides.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Place> Places { get; private set; }

    /// <summary>Recently opened archives, newest first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecent))]
    public partial IReadOnlyList<RecentArchive> Recent { get; private set; } = [];

    /// <summary>The folder shown in the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Breadcrumbs))]
    [NotifyCanExecuteChangedFor(nameof(UpCommand))]
    public partial string CurrentPath { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<DiskItem> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(HasOneSelected), nameof(HasOneFileSelected), nameof(HasOnlyFilesSelected),
        nameof(HasOnePlainFileSelected), nameof(HasOnlyArchivesSelected), nameof(OpenLabel), nameof(CanOpenSelected), nameof(CanOpenAsArchive),
        nameof(CompressLabel), nameof(ExtractLabel), nameof(TestLabel))]
    public partial IReadOnlyList<DiskItem> SelectedItems { get; set; } = [];

    /// <summary>The sidebar folder that is shown, or null while browsing elsewhere.</summary>
    [ObservableProperty]
    public partial Place? SelectedPlace { get; set; }

    /// <summary>Shown instead of the list when it is empty or cannot be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>True if there is a message in place of the list.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>True if any archive was opened before.</summary>
    public bool HasRecent => Recent.Count > 0;

    /// <summary>True if something is selected.</summary>
    public bool HasSelection => SelectedItems.Count > 0;

    /// <summary>True if exactly one item is selected.</summary>
    public bool HasOneSelected => SelectedItems.Count == 1;

    /// <summary>True if exactly one file is selected.</summary>
    public bool HasOneFileSelected => SelectedItems is [{ IsDirectory: false }];

    /// <summary>True if one or more files are selected, and no folder.</summary>
    public bool HasOnlyFilesSelected => HasSelection && !SelectedItems.Any(i => i.IsDirectory);

    /// <summary>True if exactly one file is selected that does not look like an archive.</summary>
    public bool HasOnePlainFileSelected => HasOneFileSelected && !HasOnlyArchivesSelected;

    /// <summary>True if one or more archives are selected, or parts of them, and nothing else.</summary>
    public bool HasOnlyArchivesSelected => HasOnlyFilesSelected && SelectedItems.All(LooksLikeArchive);

    /// <summary>Says what opening the selected item does.</summary>
    public string OpenLabel => IsChecksumFileSelected ? Tr.Get("dialogs.checksum.check.title") : Tr.Get("common.actions.open");

    /// <summary>True if the selected item opens in this window. Other files are only previewed.</summary>
    public bool CanOpenSelected => HasOneSelected && (!HasOnePlainFileSelected || IsChecksumFileSelected);

    /// <summary>True if the selected file can be tried as an archive, although it does not look like one.</summary>
    public bool CanOpenAsArchive => HasOnePlainFileSelected && !IsChecksumFileSelected;

    private bool IsChecksumFileSelected => HasOneFileSelected && ChecksumFile.HasUsualName(SelectedItems[0].Path);

    /// <summary>Label of the extract command.</summary>
    public string ExtractLabel => SelectedItems.Count > 1 ? Tr.Get("ribbon.buttons.extractSome", SelectedItems.Count) : Tr.Get("common.actions.extractAsk");

    /// <summary>Label of the test command.</summary>
    public string TestLabel => SelectedItems.Count > 1 ? Tr.Get("ribbon.buttons.testSome", SelectedItems.Count) : Tr.Get("common.actions.test");

    /// <summary>Label of the compress button.</summary>
    public string CompressLabel => SelectedItems.Count > 1 ? Tr.Get("ribbon.buttons.compressSome", SelectedItems.Count) : Tr.Get("ribbon.buttons.compress");

    /// <summary>Folders down to the current one, starting at the home folder where possible.</summary>
    public IReadOnlyList<FolderLink> Breadcrumbs => LinksTo(CurrentPath);

    /// <summary>The item the list should select and scroll to, or null.</summary>
    [ObservableProperty]
    public partial DiskItem? ItemToShow { get; private set; }

    /// <summary>Folders down to any folder, starting at the home folder where possible.</summary>
    /// <param name="folder">Full path.</param>
    internal IReadOnlyList<FolderLink> LinksTo(string folder)
    {
        var links = new List<FolderLink>();
        for (string? path = folder; path is not null; path = Path.GetDirectoryName(path))
        {
            bool isHome = path == _home;
            string name = isHome ? Tr.Get("places.home") : Path.GetFileName(path) is { Length: > 0 } last ? last : Tr.Get("places.computer");
            bool isFirst = isHome || Path.GetDirectoryName(path) is null;
            links.Insert(0, new FolderLink(name, path, isFirst));
            if (isHome)
            {
                break;
            }
        }

        return links;
    }

    /// <summary>True for archives, encrypted ones and parts of them, going by the name.</summary>
    internal static bool LooksLikeArchive(DiskItem item) => item.IsArchive || (!item.IsDirectory && IsArchivePart(item.Path));

    /// <summary>True for a.7z.002 and the like. The first part has the extension of an archive itself.</summary>
    private static bool IsArchivePart(string path) =>
        Path.ChangeExtension(path, null) is var whole && DiskItem.HasArchiveExtension(whole) && SplitFile.IsPartOf(path, whole);

    private bool CanGoUp => Path.GetDirectoryName(CurrentPath) is not null;

    /// <summary>Shows a folder. If it cannot be read, a message takes the place of the list.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task NavigateAsync(string path)
    {
        CurrentPath = path;
        SelectedPlace = Places.FirstOrDefault(p => p.Path == path);
        SelectedItems = [];
        Items = [];
        Message = string.Empty;
        await LoadAsync();
    }

    /// <summary>Shows the folder of a file, with the file selected.</summary>
    /// <param name="file">Full path of the file.</param>
    public async Task ShowFileAsync(string file)
    {
        ItemToShow = null;
        await NavigateAsync(Path.GetDirectoryName(file)!);
        ItemToShow = Items.FirstOrDefault(i => i.Path == file);
    }

    /// <summary>Reads the current folder again. The selection stays if nothing changed.</summary>
    public Task RefreshAsync() => LoadAsync();

    /// <summary>Puts an archive at the top of the recent list, if the user wants one.</summary>
    public void AddRecent(string path)
    {
        if (!_settings.RememberRecent)
        {
            return;
        }

        _recentFiles.Add(path);
        ShowRecent();
    }

    /// <summary>Takes an archive off the recent list. The file is not touched.</summary>
    [RelayCommand]
    public void RemoveRecent(RecentArchive item)
    {
        _recentFiles.Remove(item.Path);
        ShowRecent();
    }

    [RelayCommand]
    private void ClearRecent()
    {
        _recentFiles.Clear();
        ShowRecent();
    }

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private Task UpAsync() => NavigateAsync(Path.GetDirectoryName(CurrentPath)!);

    partial void OnSelectedPlaceChanged(Place? value)
    {
        if (value is not null && value.Path != CurrentPath)
        {
            NavigateCommand.Execute(value.Path);
        }
    }

    /// <summary>Reads the current folder. When this is done, the list shows it, also if another call took over in the meantime.</summary>
    private async Task LoadAsync()
    {
        var load = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _latestLoad = load;
        try
        {
            await LoadAsync(load);
        }
        finally
        {
            load.SetResult();
        }
    }

    private async Task LoadAsync(TaskCompletionSource load)
    {
        // Off the UI thread: folders can be slow, and macOS blocks the call while it asks for access.
        string path = CurrentPath;
        bool showHidden = _settings.ShowHidden;
        IReadOnlyList<string> encryptions = EncryptionExtensions;
        IReadOnlyList<DiskItem> items = [];
        string message;
        try
        {
            items = await Task.Run(() => DiskItem.List(path, showHidden, encryptions));
            message = items.Count == 0 ? Tr.Get("pages.explorer.empty.folder") : string.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            message = OperatingSystem.IsMacOS()
                ? Tr.Get("pages.explorer.empty.deniedMac")
                : Tr.Get("pages.explorer.empty.denied");
        }
        catch (IOException)
        {
            message = Tr.Get("pages.explorer.empty.unreadable");
        }

        // Another folder was chosen in the meantime, or this one is read again. Only the latest result counts.
        if (_latestLoad is { } latest && latest != load)
        {
            await latest.Task;
            return;
        }

        if (!Items.SequenceEqual(items))
        {
            SelectedItems = [];
            Items = items;
        }

        Message = message;
    }

    private void ShowRecent() => Recent = [.. _recentFiles.Paths.Select(p => new RecentArchive(p, Shorten(Path.GetDirectoryName(p)!)))];

    private string Shorten(string folder) =>
        folder == _home || folder.StartsWith(_home + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? "~" + folder[_home.Length..] : folder;

    /// <summary>The user's folder for downloads, or the home folder if there is none.</summary>
    internal string DownloadsFolder => _places.System.FirstOrDefault(p => p.Kind == PlaceKind.Downloads)?.Path
        ?? (Path.Combine(_home, "Downloads") is var usual && Directory.Exists(usual) ? usual : _home);

    /// <summary>Looks for disks that came or went.</summary>
    public async Task RefreshPlacesAsync()
    {
        await Task.Run(_places.Refresh);
        ShowPlaces();
    }

    /// <summary>Adds the folder that is shown to the places.</summary>
    [RelayCommand]
    private void AddPlace() => AddPlaces([CurrentPath]);

    /// <summary>Adds folders to the places.</summary>
    internal void AddPlaces(IReadOnlyList<string> folders)
    {
        foreach (string folder in folders)
        {
            _places.Add(folder);
        }
    }

    /// <summary>Hides a place, or forgets one that the user added. The folder is not touched.</summary>
    [RelayCommand]
    private void RemovePlace(Place place) => _places.Remove(place);

    /// <summary>Moves a place up.</summary>
    [RelayCommand(CanExecute = nameof(CanMovePlaceUp))]
    private void MovePlaceUp(Place place) => _places.Move(place, -1, Places);

    /// <summary>Moves a place down.</summary>
    [RelayCommand(CanExecute = nameof(CanMovePlaceDown))]
    private void MovePlaceDown(Place place) => _places.Move(place, 1, Places);

    private bool CanMovePlaceUp(Place? place) => place is not null && Places.Count > 0 && place != Places[0];

    private bool CanMovePlaceDown(Place? place) => place is not null && Places.Count > 0 && place != Places[^1];

    private void ShowPlaces()
    {
        IReadOnlyList<Place> places = _places.Shown;
        if (places.SequenceEqual(Places))
        {
            return;
        }

        // The list drops its selection when it gets other items. Without one before, there must be none after:
        // choosing a place closes the open archive.
        bool wasSelected = SelectedPlace is not null;
        Places = places;
        SelectedPlace = wasSelected ? Places.FirstOrDefault(p => p.Path == CurrentPath) : null;
    }
}