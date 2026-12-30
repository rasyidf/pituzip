namespace SevenZip.App.Services;

/// <summary>
/// A folder for unpacked and decrypted copies that only this user can read. It holds an open lock file while it is in use,
/// so that a later start can tell what a crash left behind from what another running app still needs.
/// </summary>
internal sealed class TemporaryFolder : IDisposable
{
    private const string Prefix = "pituzip-";
    private const string LockName = ".lock";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly FileStream _lock;

    /// <summary>Creates the folder.</summary>
    /// <param name="parent">Where to create it; the system's temporary folder by default.</param>
    public TemporaryFolder(string? parent = null)
    {
        // On Unix this has mode 0700, which also protects the folders in it.
        FullPath = parent is null ? Directory.CreateTempSubdirectory(Prefix).FullName
            : OperatingSystem.IsWindows() ? Directory.CreateDirectory(NewPath(parent)).FullName
            : Directory.CreateDirectory(NewPath(parent), Private).FullName;
        _lock = OpenLock(FullPath, FileMode.CreateNew);
    }

    /// <summary>Full path of the folder.</summary>
    public string FullPath { get; }

    /// <summary>Creates an empty folder inside.</summary>
    public string CreateSubfolder() => Directory.CreateDirectory(Path.Combine(FullPath, Path.GetRandomFileName())).FullName;

    /// <summary>Deletes the folders of apps that did not close properly. Those that cannot be deleted are tried again next time.</summary>
    /// <param name="parent">Where to look; the system's temporary folder by default.</param>
    /// <returns>The number of deleted folders.</returns>
    public static int DeleteLeftovers(string? parent = null)
    {
        int deleted = 0;
        try
        {
            foreach (string folder in Directory.EnumerateDirectories(parent ?? Path.GetTempPath(), Prefix + "*"))
            {
                deleted += TryDeleteLeftover(folder) ? 1 : 0;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return deleted;
    }

    /// <summary>Deletes a folder with its content. Files that another program still uses stay.</summary>
    public static void DeleteQuietly(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Deletes the folder.</summary>
    public void Dispose()
    {
        try
        {
            Delete(FullPath, _lock);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool TryDeleteLeftover(string folder)
    {
        try
        {
            // Others can create folders in /tmp on Linux. Only one made here is private, and none is a link.
            if (new DirectoryInfo(folder).LinkTarget is not null
                || (!OperatingSystem.IsWindows() && File.GetUnixFileMode(folder) != Private))
            {
                return false;
            }

            Delete(folder, OpenLock(folder, FileMode.Open));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // In use, not ours, or a file in it is still open.
            return false;
        }
    }

    /// <summary>Deletes the lock last, so that a folder that cannot be emptied yet is found again.</summary>
    private static void Delete(string folder, FileStream lockFile)
    {
        using (lockFile)
        {
            foreach (string inner in Directory.EnumerateDirectories(folder))
            {
                try
                {
                    Directory.Delete(inner, recursive: true);
                }
                catch (DirectoryNotFoundException)
                {
                    // A task that was just stopped deletes its own folder at the same time.
                }
            }
        }

        Directory.Delete(folder, recursive: true);
    }

    private static string NewPath(string parent) => Path.Combine(parent, Prefix + Path.GetRandomFileName());

    private static FileStream OpenLock(string folder, FileMode mode) =>
        new(Path.Combine(folder, LockName), mode, FileAccess.ReadWrite, FileShare.None);
}