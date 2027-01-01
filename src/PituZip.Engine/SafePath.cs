namespace PituZip.Engine;

/// <summary>Maps untrusted archive paths to disk paths that stay inside a destination folder.</summary>
internal static class SafePath
{
    private static readonly string[] WindowsDeviceNames =
    [
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>Splits an archive path into safe segments, or returns null if it must not be extracted.</summary>
    internal static string[]? Split(string entryPath, bool windows)
    {
        if (entryPath.Length == 0 || entryPath[0] == '/' || entryPath.Contains('\0') || (windows && entryPath[0] == '\\'))
        {
            return null;
        }

        string[] segments = entryPath.Split(windows ? ['/', '\\'] : ['/'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Contains("."))
        {
            segments = [.. segments.Where(s => s != ".")];
        }

        return segments.Contains("..") || (windows && !segments.All(IsValidOnWindows)) ? null : segments;
    }

    /// <summary>Spelling-independent form of an archive path, for comparing names inside one archive.</summary>
    internal static string Normalize(string entryPath)
    {
        string path = OperatingSystem.IsWindows() ? entryPath.Replace('\\', '/') : entryPath;
        foreach (Range range in path.AsSpan().Split('/'))
        {
            if (path.AsSpan(range) is "" or ".")
            {
                return string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(s => s != "."));
            }
        }

        // Nearly all paths are in this form already.
        return path;
    }

    /// <summary>True if any existing folder between the root and the target is a link that could lead elsewhere.</summary>
    internal static bool CrossesLink(string root, ReadOnlySpan<string> folders)
    {
        string current = root;
        foreach (string folder in folders)
        {
            current = Path.Combine(current, folder);
            var info = new DirectoryInfo(current);
            if (info.IsLink)
            {
                return true;
            }

            if (!info.Exists)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// True if a link leads to a place below the destination. Going up is only allowed at the start: after a name, "a/.." could
    /// first follow another link, and then mean a folder somewhere else.
    /// </summary>
    /// <param name="depth">Number of folders between the destination and the link.</param>
    /// <param name="target">Where the link leads.</param>
    /// <param name="windows">True for the rules of Windows.</param>
    internal static bool StaysInside(int depth, string target, bool windows)
    {
        if (target.Length == 0 || target[0] == '/' || target.Contains('\0') || (windows && target[0] == '\\'))
        {
            return false;
        }

        string[] segments = [.. target.Split(windows ? ['/', '\\'] : ['/'], StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".")];
        int up = segments.TakeWhile(s => s == "..").Count();
        string[] rest = segments[up..];
        return up <= depth && !rest.Contains("..") && (!windows || rest.All(IsValidOnWindows));
    }

    private static bool IsValidOnWindows(string segment)
    {
        // ':' would open an alternate stream, and Windows drops trailing dots and spaces.
        if (segment.Any(c => c < ' ' || "<>:\"|?*".Contains(c)) || segment[^1] is '.' or ' ')
        {
            return false;
        }

        string stem = segment.Split('.')[0].TrimEnd(' ');
        return !WindowsDeviceNames.Contains(stem, StringComparer.OrdinalIgnoreCase);
    }
}