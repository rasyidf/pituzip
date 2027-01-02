using System.Diagnostics.CodeAnalysis;

using CommunityToolkit.Mvvm.ComponentModel;

using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Services;

/// <summary>Colours of the app.</summary>
public enum AppTheme
{
    /// <summary>Same as the system.</summary>
    System,

    /// <summary>Always light.</summary>
    Light,

    /// <summary>Always dark.</summary>
    Dark,
}

/// <summary>What the window shows when the app starts without a file.</summary>
public enum StartupView
{
    /// <summary>The one the user switched to last.</summary>
    LastUsed,

    /// <summary>The start page.</summary>
    Start,

    /// <summary>The file explorer.</summary>
    Explorer,
}

/// <summary>What a double-click does with a file that is not an archive.</summary>
public enum FileAction
{
    /// <summary>Shows it in PituZip.</summary>
    Preview,

    /// <summary>Opens it with the app the system uses for it.</summary>
    DefaultApp,
}

/// <summary>When there is an icon in the menu bar, or in the notification area.</summary>
public enum MenuBarIcon
{
    /// <summary>While long work runs.</summary>
    WhileWorking,

    /// <summary>As long as the app runs.</summary>
    Always,

    /// <summary>Never.</summary>
    Never,
}

/// <summary>Whether files that are no longer needed go to the trash.</summary>
public enum TrashMode
{
    /// <summary>They stay.</summary>
    Never,

    /// <summary>The user is asked when the work is done.</summary>
    Ask,

    /// <summary>They go, if nothing is missing.</summary>
    Always,
}

/// <summary>Which folder the dialog for extracting suggests.</summary>
public enum ExtractTarget
{
    /// <summary>One beside the archive, with its name.</summary>
    BesideArchive,

    /// <summary>One with the name of the archive, where the user extracted last.</summary>
    LastUsed,
}

/// <summary>Choices that are remembered. Every change is stored at once. Passwords are never part of this.</summary>
public sealed partial class AppSettings : ObservableObject
{
    private readonly string _filePath;

    /// <summary>Loads the settings, or uses the defaults if there are none.</summary>
    /// <param name="filePath">Where they are kept.</param>
    public AppSettings(string filePath)
    {
        Values values = JsonFile.Load(filePath, StoredJson.Default.Settings) ?? new Values();
        Apply(values);
        PreviousApps = values.PreviousApps ?? new Dictionary<string, string>();
        Presets = [.. (values.Presets ?? []).OfType<CompressPreset>().Where(p => p is { Name.Length: > 0, Format: not null, Volumes: not null, Parameters: not null }
            && Enum.IsDefined(p.Level) && Enum.IsDefined(p.Strength) && Enum.IsDefined(p.Method)
            && Enum.IsDefined(p.Stamp) && Enum.IsDefined(p.Existing))];

        // Set last, so that loading does not write the file again.
        _filePath = filePath;
        PropertyChanged += (_, _) => Save();
    }

    /// <summary>The usual location in the user's application data folder.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PituZip", "settings.json");

    /// <summary>Show the details sidebar.</summary>
    [ObservableProperty]
    public partial bool ShowDetails { get; set; }

    /// <summary>Show the sidebar with places and recent archives in the explorer.</summary>
    [ObservableProperty]
    public partial bool ShowPlaces { get; set; }

    /// <summary>Show the places in the sidebar, and not only their heading.</summary>
    [ObservableProperty]
    public partial bool PlacesOpen { get; set; }

    /// <summary>Show the recent archives in the sidebar, and not only their heading.</summary>
    [ObservableProperty]
    public partial bool RecentOpen { get; set; }

    /// <summary>Ids of the places that the sidebar leaves out.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> HiddenPlaces { get; set; }

    /// <summary>Folders that the user added to the places.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> AddedPlaces { get; set; }

    /// <summary>Ids of the places in the order of the user. Those that are missing come last.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> PlaceOrder { get; set; }

    /// <summary>Width of the sidebar with the places.</summary>
    [ObservableProperty]
    public partial double PlacesWidth { get; set; }

    /// <summary>Width of the details sidebar.</summary>
    [ObservableProperty]
    public partial double DetailsWidth { get; set; }

    /// <summary>Height of the places above the recent archives, or null for what they need.</summary>
    [ObservableProperty]
    public partial double? PlacesHeight { get; set; }

    /// <summary>What to show when the app starts.</summary>
    [ObservableProperty]
    public partial StartupView Startup { get; set; }

    /// <summary>True if the user switched to the explorer last, false for the start page.</summary>
    [ObservableProperty]
    public partial bool UsedExplorer { get; set; }

    /// <summary>Show hidden files in the file browser.</summary>
    [ObservableProperty]
    public partial bool ShowHidden { get; set; }

    [ObservableProperty]
    public partial AppTheme Theme { get; set; }

    /// <summary>Id of the last used format for new archives. It may belong to a plugin that is gone.</summary>
    [ObservableProperty]
    public partial string Format { get; set; }

    /// <summary>Last used compression strength.</summary>
    [ObservableProperty]
    public partial CompressionStrength Strength { get; set; }

    /// <summary>Leave .DS_Store and similar files out of new archives.</summary>
    [ObservableProperty]
    public partial bool SkipSystemFiles { get; set; }

    /// <summary>Test new archives after writing them.</summary>
    [ObservableProperty]
    public partial bool TestAfterCreate { get; set; }

    /// <summary>Show the folder after extracting.</summary>
    [ObservableProperty]
    public partial bool OpenAfterExtract { get; set; }

    /// <summary>Whether an archive goes to the trash once everything in it was extracted.</summary>
    [ObservableProperty]
    public partial TrashMode TrashArchives { get; set; }

    /// <summary>Show a new archive in the system's file manager.</summary>
    [ObservableProperty]
    public partial bool ShowAfterCreate { get; set; }

    /// <summary>Whether the originals go to the trash once a new archive has everything and passed a test.</summary>
    [ObservableProperty]
    public partial TrashMode TrashOriginals { get; set; }

    /// <summary>How many controls the dialogs show.</summary>
    [ObservableProperty]
    public partial ControlLevel Level { get; set; }

    /// <summary>Id of the way archives are listed.</summary>
    [ObservableProperty]
    public partial string View { get; set; }

    /// <summary>Ids of the shown columns, or null for the default ones.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string>? Columns { get; set; }

    /// <summary>Last used choice of folders to create when extracting.</summary>
    [ObservableProperty]
    public partial PathMode ExtractPaths { get; set; }

    /// <summary>Leave out a top folder that has the same name as the destination.</summary>
    [ObservableProperty]
    public partial bool AvoidDuplicateRoot { get; set; }

    /// <summary>Open the progress window for work that takes a while.</summary>
    [ObservableProperty]
    public partial bool ShowProgressWindow { get; set; }

    /// <summary>Keep the progress window open with the result when the work is done.</summary>
    [ObservableProperty]
    public partial bool KeepProgressWindow { get; set; }

    /// <summary>Show only the total in the progress window.</summary>
    [ObservableProperty]
    public partial bool CompactProgress { get; set; }

    /// <summary>Let the user save passwords, and use those that fit. The system keeps them, not this file.</summary>
    [ObservableProperty]
    public partial bool SavePasswords { get; set; }

    /// <summary>Show the status bar.</summary>
    [ObservableProperty]
    public partial bool ShowStatusBar { get; set; }

    /// <summary>What a double-click does with a file that is not an archive.</summary>
    [ObservableProperty]
    public partial FileAction OpenFilesWith { get; set; }

    /// <summary>Keep a list of the archives that were opened last.</summary>
    [ObservableProperty]
    public partial bool RememberRecent { get; set; }

    /// <summary>What the dialog for extracting starts with for files that exist. It does not change this.</summary>
    [ObservableProperty]
    public partial OverwriteMode Overwrite { get; set; }

    /// <summary>Which folder the dialog for extracting suggests.</summary>
    [ObservableProperty]
    public partial ExtractTarget ExtractTo { get; set; }

    /// <summary>The folder for <see cref="ExtractTarget.LastUsed"/>, if there is one.</summary>
    [ObservableProperty]
    public partial string? LastExtractFolder { get; set; }

    /// <summary>The language of the app, such as "de-DE". Empty for that of the system. It changes with the next start.</summary>
    [ObservableProperty]
    public partial string Language { get; set; }

    /// <summary>When to show the icon in the menu bar.</summary>
    [ObservableProperty]
    public partial MenuBarIcon MenuBarIcon { get; set; }

    /// <summary>The apps that opened archives before this one did, by extension.</summary>
    [ObservableProperty]
    public partial IReadOnlyDictionary<string, string> PreviousApps { get; set; }

    /// <summary>Named choices for new archives, by name.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CompressPreset> Presets { get; set; }

    /// <summary>Finds a preset by its name. Upper and lower case are the same.</summary>
    public CompressPreset? FindPreset(string name) => Presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Replaces all presets, and sorts them by name.</summary>
    public void StorePresets(IEnumerable<CompressPreset> presets) =>
        Presets = [.. presets.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>True if the user wants to see a column.</summary>
    public bool IsColumnShown(ListColumn column) => Columns?.Contains(column.Id) ?? column.IsDefault;

    /// <summary>Shows or hides a column.</summary>
    /// <param name="all">All columns there are.</param>
    /// <param name="column">The one to change.</param>
    /// <param name="show">Whether to show it.</param>
    public void ShowColumn(IEnumerable<ListColumn> all, ListColumn column, bool show) =>
        Columns = [.. all.Where(c => c == column ? show : IsColumnShown(c)).Select(c => c.Id)];

    /// <summary>Goes back to the defaults. Presets stay, as they are the user's own work.</summary>
    public void Reset() => Apply(new Values());

    [MemberNotNull(nameof(Format), nameof(View), nameof(HiddenPlaces), nameof(AddedPlaces), nameof(PlaceOrder))]
    private void Apply(Values values)
    {
        ShowDetails = values.ShowDetails;
        ShowPlaces = values.ShowPlaces;
        PlacesOpen = values.PlacesOpen;
        RecentOpen = values.RecentOpen;
        HiddenPlaces = [.. (values.HiddenPlaces ?? []).OfType<string>()];
        AddedPlaces = [.. (values.AddedPlaces ?? []).OfType<string>().Where(Path.IsPathFullyQualified).Distinct()];
        PlaceOrder = [.. (values.PlaceOrder ?? []).OfType<string>()];
        PlacesWidth = values.PlacesWidth;
        DetailsWidth = values.DetailsWidth;
        PlacesHeight = values.PlacesHeight;
        ShowHidden = values.ShowHidden;
        Startup = Enum.IsDefined(values.Startup) ? values.Startup : StartupView.LastUsed;
        UsedExplorer = values.UsedExplorer;
        Theme = Enum.IsDefined(values.Theme) ? values.Theme : AppTheme.System;
        Format = values.Format ?? "7z";
        Strength = Enum.IsDefined(values.Strength) ? values.Strength : CompressionStrength.Normal;
        SkipSystemFiles = values.SkipSystemFiles;
        TestAfterCreate = values.TestAfterCreate;
        OpenAfterExtract = values.OpenAfterExtract;
        TrashArchives = Enum.IsDefined(values.TrashArchives) ? values.TrashArchives : TrashMode.Never;
        ShowAfterCreate = values.ShowAfterCreate;
        TrashOriginals = Enum.IsDefined(values.TrashOriginals) ? values.TrashOriginals : TrashMode.Never;
        Level = Enum.IsDefined(values.Level) ? values.Level : ControlLevel.Simple;
        View = values.View ?? string.Empty;
        Columns = values.Columns;
        ExtractPaths = Enum.IsDefined(values.ExtractPaths) ? values.ExtractPaths : PathMode.Full;
        AvoidDuplicateRoot = values.AvoidDuplicateRoot;
        ShowProgressWindow = values.ShowProgressWindow;
        KeepProgressWindow = values.KeepProgressWindow;
        CompactProgress = values.CompactProgress;
        SavePasswords = values.SavePasswords;
        ShowStatusBar = values.ShowStatusBar;
        OpenFilesWith = Enum.IsDefined(values.OpenFilesWith) ? values.OpenFilesWith : FileAction.Preview;
        RememberRecent = values.RememberRecent;
        Overwrite = Enum.IsDefined(values.Overwrite) ? values.Overwrite : OverwriteMode.Skip;
        ExtractTo = Enum.IsDefined(values.ExtractTo) ? values.ExtractTo : ExtractTarget.BesideArchive;
        LastExtractFolder = values.LastExtractFolder;
        Language = values.Language ?? string.Empty;
        MenuBarIcon = Enum.IsDefined(values.MenuBarIcon) ? values.MenuBarIcon : MenuBarIcon.WhileWorking;
    }

    private void Save() => JsonFile.Save(_filePath, new Values
    {
        ShowDetails = ShowDetails,
        ShowPlaces = ShowPlaces,
        PlacesOpen = PlacesOpen,
        RecentOpen = RecentOpen,
        HiddenPlaces = HiddenPlaces,
        AddedPlaces = AddedPlaces,
        PlaceOrder = PlaceOrder,
        PlacesWidth = PlacesWidth,
        DetailsWidth = DetailsWidth,
        PlacesHeight = PlacesHeight,
        ShowHidden = ShowHidden,
        Startup = Startup,
        UsedExplorer = UsedExplorer,
        Theme = Theme,
        Format = Format,
        Strength = Strength,
        SkipSystemFiles = SkipSystemFiles,
        TestAfterCreate = TestAfterCreate,
        OpenAfterExtract = OpenAfterExtract,
        TrashArchives = TrashArchives,
        ShowAfterCreate = ShowAfterCreate,
        TrashOriginals = TrashOriginals,
        Level = Level,
        View = View,
        Columns = Columns,
        ExtractPaths = ExtractPaths,
        AvoidDuplicateRoot = AvoidDuplicateRoot,
        ShowProgressWindow = ShowProgressWindow,
        KeepProgressWindow = KeepProgressWindow,
        CompactProgress = CompactProgress,
        SavePasswords = SavePasswords,
        ShowStatusBar = ShowStatusBar,
        OpenFilesWith = OpenFilesWith,
        RememberRecent = RememberRecent,
        Overwrite = Overwrite,
        ExtractTo = ExtractTo,
        LastExtractFolder = LastExtractFolder,
        Language = Language,
        MenuBarIcon = MenuBarIcon,
        PreviousApps = PreviousApps,
        Presets = Presets,
    }, StoredJson.Default.Settings);

    // The stored form, with the defaults.
    internal sealed record Values
    {
        public bool ShowDetails { get; set; } = true;

        public bool ShowPlaces { get; set; } = true;

        public bool PlacesOpen { get; set; } = true;

        public bool RecentOpen { get; set; } = true;

        public IReadOnlyList<string?>? HiddenPlaces { get; set; }

        public IReadOnlyList<string?>? AddedPlaces { get; set; }

        public IReadOnlyList<string?>? PlaceOrder { get; set; }

        public double PlacesWidth { get; set; } = 220;

        public double DetailsWidth { get; set; } = 280;

        public double? PlacesHeight { get; set; }

        public bool ShowHidden { get; set; }

        public StartupView Startup { get; set; }

        public bool UsedExplorer { get; set; }

        public AppTheme Theme { get; set; }

        public string? Format { get; set; }

        public CompressionStrength Strength { get; set; } = CompressionStrength.Normal;

        public bool SkipSystemFiles { get; set; }

        public bool TestAfterCreate { get; set; }

        public bool OpenAfterExtract { get; set; }

        public TrashMode TrashArchives { get; set; }

        public bool ShowAfterCreate { get; set; }

        public TrashMode TrashOriginals { get; set; }

        public ControlLevel Level { get; set; }

        public string? View { get; set; }

        public IReadOnlyList<string>? Columns { get; set; }

        public PathMode ExtractPaths { get; set; }

        public bool AvoidDuplicateRoot { get; set; }

        public bool ShowProgressWindow { get; set; } = true;

        public bool KeepProgressWindow { get; set; }

        public bool CompactProgress { get; set; }

        public bool SavePasswords { get; set; }

        public bool ShowStatusBar { get; set; } = true;

        public FileAction OpenFilesWith { get; set; }

        public bool RememberRecent { get; set; } = true;

        public OverwriteMode Overwrite { get; set; }

        public ExtractTarget ExtractTo { get; set; }

        public string? LastExtractFolder { get; set; }

        public string? Language { get; set; }

        public MenuBarIcon MenuBarIcon { get; set; }

        public IReadOnlyDictionary<string, string>? PreviousApps { get; set; }

        public IReadOnlyList<CompressPreset?>? Presets { get; set; }
    }
}