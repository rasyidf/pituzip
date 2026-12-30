namespace SevenZip.Engine;

/// <summary>Decides where the items of an archive go below the destination.</summary>
internal sealed class ExtractPlacement
{
    private readonly ExtractOptions _options;
    private readonly string[] _base;

    /// <param name="entries">All items of the archive.</param>
    /// <param name="destination">Full path of the target folder, or null to test without writing.</param>
    /// <param name="options">Folders to create.</param>
    public ExtractPlacement(IReadOnlyList<ArchiveEntry> entries, string? destination, ExtractOptions options)
    {
        _options = options;
        _base = FindBase(entries, destination, options);
    }

    /// <summary>Works out the path below the destination. Returns null for folders that are not wanted.</summary>
    /// <param name="segments">The path in the archive, from <see cref="SafePath.Split"/>.</param>
    /// <param name="isDirectory">True for folders.</param>
    public string[]? Place(string[] segments, bool isDirectory)
    {
        if (_options.Paths == PathMode.None)
        {
            return isDirectory ? null : [segments[^1]];
        }

        // Every item has the base above it, except the base itself, its parents, and items from elsewhere in the archive.
        int shared = segments.Zip(_base).TakeWhile(p => p.First == p.Second).Count();
        return shared == _base.Length && segments.Length > shared ? segments[shared..]
            : shared == segments.Length && isDirectory && _base.Length > 0 ? null
            : segments;
    }

    /// <summary>Finds the folder of the archive that becomes the destination.</summary>
    private static string[] FindBase(IReadOnlyList<ArchiveEntry> entries, string? destination, ExtractOptions options)
    {
        bool windows = OperatingSystem.IsWindows();
        if (options.Paths == PathMode.Relative)
        {
            return SafePath.Split(options.BaseFolder, windows) ?? [];
        }

        if (options.Paths != PathMode.Full || !options.AvoidDuplicateRoot || destination is null)
        {
            return [];
        }

        // Looks at the whole archive, so that a second run for items with another password uses the same place.
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(destination));
        return entries.Count > 0 && entries.All(e => SafePath.Split(e.Path, windows) is { Length: > 0 } s
            && s[0] == name && (s.Length > 1 || e.IsDirectory)) ? [name] : [];
    }
}