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

    private const int Attempts = 10;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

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

    /// <summary>
    /// Deletes the folder. On Windows a virus scanner, or a task that was just stopped, can keep something in it busy for a
    /// moment, so this tries for half a second. What is left then goes at a later start.
    /// </summary>
    public void Dispose()
    {
        using (_lock)
        {
            for (int attempt = 1; !TryEmpty(FullPath) && attempt < Attempts; attempt++)
            {
                Thread.Sleep(Pause);
            }
        }

        for (int attempt = 1; !TryDelete(FullPath) && attempt < Attempts; attempt++)
        {
            Thread.Sleep(Pause);
        }
    }

    private static bool TryEmpty(string folder) => Try(() => Empty(folder));

    private static bool TryDelete(string folder) => Try(() =>
    {
        // Without its lock file, a later start would not find the folder again. So keep that if anything else is left.
        if (!Directory.EnumerateDirectories(folder).Any())
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    private static bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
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
            Empty(folder);
        }

        Directory.Delete(folder, recursive: true);
    }

    private static void Empty(string folder)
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

    private static string NewPath(string parent) => Path.Combine(parent, Prefix + Path.GetRandomFileName());

    private static FileStream OpenLock(string folder, FileMode mode) =>
        new(Path.Combine(folder, LockName), mode, FileAccess.ReadWrite, FileShare.None);
}