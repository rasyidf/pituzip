using PituZip.App.Models;

namespace PituZip.App.Services;

/// <summary>Finds the places that each system has: the folders of the user, cloud folders and disks.</summary>
internal static class SystemPlaces
{
    private const string CloudOnMac = "Library/Mobile Documents/com~apple~CloudDocs";

    /// <summary>The places of this computer, the home folder first.</summary>
    /// <param name="home">The user's home folder.</param>
    public static IReadOnlyList<Place> Find(string home) =>
        OperatingSystem.IsMacOS() ? OnMac(home, "/Volumes")
        : OperatingSystem.IsWindows() ? OnWindows(home)
        : OnLinux(home, ["/run/media/" + Environment.UserName, "/media/" + Environment.UserName, "/mnt"]);

    /// <summary>The folders in the home folder, iCloud Drive and the mounted disks.</summary>
    /// <param name="home">The user's home folder.</param>
    /// <param name="volumes">Where the system mounts disks.</param>
    internal static IReadOnlyList<Place> OnMac(string home, string volumes) =>
    [
        // The Finder translates these names, but on the disk they are English.
        .. UserFolders(home, Path.Combine(home, "Desktop"), Path.Combine(home, "Documents"), Path.Combine(home, "Downloads")),
        .. Existing(new Place("cloud", "iCloud Drive", Path.Combine(home, CloudOnMac), PlaceKind.Cloud)),
        .. Folders(volumes).Where(d => !d.Name.StartsWith("com.apple.", StringComparison.Ordinal))
            .Select(d => Disk(d.Name, d.LinkTarget == "/" ? "/" : d.FullName)),
    ];

    /// <summary>The folders in the home folder by the names that the desktop gave them, the computer and mounted disks.</summary>
    /// <param name="home">The user's home folder.</param>
    /// <param name="mounts">Where the system mounts disks.</param>
    internal static IReadOnlyList<Place> OnLinux(string home, IReadOnlyList<string> mounts)
    {
        Dictionary<string, string> named = ReadUserFolders(home);
        return
        [
            .. UserFolders(home, named.GetValueOrDefault("DESKTOP", Path.Combine(home, "Desktop")),
                named.GetValueOrDefault("DOCUMENTS", Path.Combine(home, "Documents")), named.GetValueOrDefault("DOWNLOAD", Path.Combine(home, "Downloads"))),
            Disk(Tr.Get("places.computer"), "/"),
            .. mounts.SelectMany(Folders).Select(d => Disk(d.Name, d.FullName)),
        ];
    }

    /// <summary>The folders of the user, which can be moved elsewhere, OneDrive and the drives.</summary>
    private static IReadOnlyList<Place> OnWindows(string home)
    {
        // Another home folder than the real one is only used by the tests.
        bool isReal = home == Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string Known(Environment.SpecialFolder folder, string name) =>
            isReal && Environment.GetFolderPath(folder) is { Length: > 0 } path ? path : Path.Combine(home, name);
        string? cloud = isReal ? Environment.GetEnvironmentVariable("OneDrive") : null;
        return
        [
            .. UserFolders(home, Known(Environment.SpecialFolder.DesktopDirectory, "Desktop"),
                Known(Environment.SpecialFolder.MyDocuments, "Documents"), Path.Combine(home, "Downloads")),
            .. string.IsNullOrEmpty(cloud) ? [] : Existing(new Place("cloud", "OneDrive", cloud, PlaceKind.Cloud)),
            .. DriveInfo.GetDrives().Select(d => Disk(NameOf(d), d.Name)),
        ];
    }

    private static IEnumerable<Place> UserFolders(string home, string desktop, string documents, string downloads) =>
    [
        new Place("home", Tr.Get("places.home"), home, PlaceKind.Home),

        // A desktop without one of these uses the home folder for it.
        .. Existing(new Place("desktop", Tr.Get("places.desktop"), desktop, PlaceKind.Desktop),
            new Place("documents", Tr.Get("places.documents"), documents, PlaceKind.Documents),
            new Place("downloads", Tr.Get("places.downloads"), downloads, PlaceKind.Downloads)).Where(p => p.Path != home),
    ];

    private static IEnumerable<Place> Existing(params Place[] places) => places.Where(p => Directory.Exists(p.Path));

    private static Place Disk(string name, string path) => new("disk:" + path, name, path, PlaceKind.Disk);

    private static string NameOf(DriveInfo drive)
    {
        string letter = drive.Name.TrimEnd('\\');
        try
        {
            // Other kinds can take long to answer, such as a server that is gone.
            return drive.DriveType == DriveType.Fixed && drive.VolumeLabel is { Length: > 0 } label ? $"{label} ({letter})" : letter;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return letter;
        }
    }

    private static IReadOnlyList<DirectoryInfo> Folders(string parent)
    {
        try
        {
            return [.. new DirectoryInfo(parent).EnumerateDirectories().Where(d => !d.Name.StartsWith('.')).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Reads lines such as XDG_DOWNLOAD_DIR="$HOME/Unduhan".</summary>
    private static Dictionary<string, string> ReadUserFolders(string home)
    {
        var folders = new Dictionary<string, string>();
        try
        {
            foreach (string line in File.ReadLines(Path.Combine(home, ".config", "user-dirs.dirs")))
            {
                if (line.Trim().Split('=', 2) is [var key, var value] && key.StartsWith("XDG_", StringComparison.Ordinal) && key.EndsWith("_DIR", StringComparison.Ordinal))
                {
                    string path = value.Trim('"').Replace("$HOME", home, StringComparison.Ordinal);
                    folders[key[4..^4]] = path.Length > 1 ? path.TrimEnd('/') : path;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not every desktop has this file.
        }

        return folders;
    }
}