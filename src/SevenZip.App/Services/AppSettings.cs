using CommunityToolkit.Mvvm.ComponentModel;

using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Services;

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

/// <summary>Choices that are remembered. Every change is stored at once. Passwords are never part of this.</summary>
public sealed partial class AppSettings : ObservableObject
{
    private readonly string _filePath;

    /// <summary>Loads the settings, or uses the defaults if there are none.</summary>
    /// <param name="filePath">Where they are kept.</param>
    public AppSettings(string filePath)
    {
        Values values = JsonFile.Load<Values>(filePath) ?? new Values();
        ShowDetails = values.ShowDetails;
        ShowPlaces = values.ShowPlaces;
        ShowHidden = values.ShowHidden;
        Startup = Enum.IsDefined(values.Startup) ? values.Startup : StartupView.LastUsed;
        UsedExplorer = values.UsedExplorer;
        Theme = Enum.IsDefined(values.Theme) ? values.Theme : AppTheme.System;
        Format = values.Format ?? "7z";
        Strength = Enum.IsDefined(values.Strength) ? values.Strength : CompressionStrength.Normal;
        SkipSystemFiles = values.SkipSystemFiles;
        TestAfterCreate = values.TestAfterCreate;
        OpenAfterExtract = values.OpenAfterExtract;
        Level = Enum.IsDefined(values.Level) ? values.Level : ControlLevel.Simple;
        View = values.View ?? string.Empty;
        Columns = values.Columns;
        ExtractPaths = Enum.IsDefined(values.ExtractPaths) ? values.ExtractPaths : PathMode.Full;
        AvoidDuplicateRoot = values.AvoidDuplicateRoot;
        ShowProgressWindow = values.ShowProgressWindow;
        Presets = [.. (values.Presets ?? []).OfType<CompressPreset>().Where(p => p is { Name.Length: > 0, Format: not null, Volumes: not null, Parameters: not null }
            && Enum.IsDefined(p.Level) && Enum.IsDefined(p.Strength) && Enum.IsDefined(p.Method))];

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

    /// <summary>Named choices for new archives, by name.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CompressPreset> Presets { get; set; }

    /// <summary>True if the user wants to see a column.</summary>
    public bool IsColumnShown(ListColumn column) => Columns?.Contains(column.Id) ?? column.IsDefault;

    /// <summary>Shows or hides a column.</summary>
    /// <param name="all">All columns there are.</param>
    /// <param name="column">The one to change.</param>
    /// <param name="show">Whether to show it.</param>
    public void ShowColumn(IEnumerable<ListColumn> all, ListColumn column, bool show) =>
        Columns = [.. all.Where(c => c == column ? show : IsColumnShown(c)).Select(c => c.Id)];

    private void Save() => JsonFile.Save(_filePath, new Values
    {
        ShowDetails = ShowDetails,
        ShowPlaces = ShowPlaces,
        ShowHidden = ShowHidden,
        Startup = Startup,
        UsedExplorer = UsedExplorer,
        Theme = Theme,
        Format = Format,
        Strength = Strength,
        SkipSystemFiles = SkipSystemFiles,
        TestAfterCreate = TestAfterCreate,
        OpenAfterExtract = OpenAfterExtract,
        Level = Level,
        View = View,
        Columns = Columns,
        ExtractPaths = ExtractPaths,
        AvoidDuplicateRoot = AvoidDuplicateRoot,
        ShowProgressWindow = ShowProgressWindow,
        Presets = Presets,
    });

    // The stored form, with the defaults.
    private sealed record Values
    {
        public bool ShowDetails { get; init; } = true;

        public bool ShowPlaces { get; init; } = true;

        public bool ShowHidden { get; init; }

        public StartupView Startup { get; init; }

        public bool UsedExplorer { get; init; }

        public AppTheme Theme { get; init; }

        public string? Format { get; init; }

        public CompressionStrength Strength { get; init; } = CompressionStrength.Normal;

        public bool SkipSystemFiles { get; init; }

        public bool TestAfterCreate { get; init; }

        public bool OpenAfterExtract { get; init; }

        public ControlLevel Level { get; init; }

        public string? View { get; init; }

        public IReadOnlyList<string>? Columns { get; init; }

        public PathMode ExtractPaths { get; init; }

        public bool AvoidDuplicateRoot { get; init; }

        public bool ShowProgressWindow { get; init; } = true;

        public IReadOnlyList<CompressPreset?>? Presets { get; init; }
    }
}