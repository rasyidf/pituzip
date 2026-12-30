namespace SevenZip.App.Services.Integration;

/// <summary>A kind of archive that the system can open with this app.</summary>
/// <param name="Extension">Its extension without the dot.</param>
/// <param name="MimeTypes">Its names on Linux.</param>
public sealed record ArchiveType(string Extension, params IReadOnlyList<string> MimeTypes)
{
    /// <summary>The types offered in the settings.</summary>
    public static IReadOnlyList<ArchiveType> All { get; } =
    [
        new("7z", "application/x-7z-compressed"),
        new("zip", "application/zip"),
        new("rar", "application/vnd.rar", "application/x-rar"),
        new("tar", "application/x-tar"),
        new("gz", "application/gzip"),
        new("tgz", "application/x-compressed-tar"),
        new("bz2", "application/x-bzip2", "application/x-bzip"),
        new("xz", "application/x-xz"),
        new("zst", "application/zstd"),
        new("iso", "application/x-cd-image", "application/vnd.efi.iso"),
        new("cab", "application/vnd.ms-cab-compressed"),
    ];
}

/// <summary>Which app opens a kind of archive.</summary>
/// <param name="Type">The kind.</param>
/// <param name="App">Name of the app, or null for none.</param>
/// <param name="Id">How the system calls it.</param>
/// <param name="IsThis">True if it is this app.</param>
public sealed record TypeState(ArchiveType Type, string? App, string? Id, bool IsThis);

/// <summary>What the system lets an app do outside its own window.</summary>
public interface ISystemIntegration
{
    /// <summary>Why nothing can be changed, or null if it can.</summary>
    string? Obstacle { get; }

    /// <summary>True if <see cref="SetAppAsync"/> works. Otherwise the user chooses in the settings of the system.</summary>
    bool CanSetApps { get; }

    /// <summary>True if the file manager can show commands of this app.</summary>
    bool HasContextMenu { get; }

    /// <summary>Whether it shows them, and on Windows also offers the app for archives.</summary>
    bool IsInContextMenu { get; set; }

    /// <summary>How the system calls this app.</summary>
    string OwnId { get; }

    /// <summary>The app that comes with the system for archives, or null.</summary>
    string? UsualId { get; }

    /// <summary>Finds out which apps open the archives. Types the system does not know are left out.</summary>
    Task<IReadOnlyList<TypeState>> ReadAsync();

    /// <summary>Chooses the app for a kind of archive.</summary>
    /// <param name="type">The kind.</param>
    /// <param name="id">How the system calls the app.</param>
    /// <returns>True if it worked.</returns>
    Task<bool> SetAppAsync(ArchiveType type, string id);

    /// <summary>Opens the page of the system settings for this, where there is one.</summary>
    void OpenSystemSettings();
}

/// <summary>Finds the integration for this system.</summary>
public static class SystemIntegration
{
    /// <summary>Creates it.</summary>
    public static ISystemIntegration Create() =>
        OperatingSystem.IsMacOS() ? new MacIntegration()
        : OperatingSystem.IsWindows() ? new WindowsIntegration(Environment.ProcessPath ?? string.Empty)
        : new LinuxIntegration();
}