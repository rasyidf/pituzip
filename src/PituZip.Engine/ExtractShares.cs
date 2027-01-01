namespace PituZip.Engine;

/// <summary>Divides the items of a zip file, so that several copies of the engine can extract them at the same time.</summary>
internal static class ExtractShares
{
    // More hardly helps: with 15 threads, a folder took 10 % less time than with 8.
    private const int MaxThreads = 8;

    // Creating a file costs about as much as unpacking this many bytes. A rough guess.
    private const long WorkPerFile = 64 << 10;

    // Opening another copy is not worth it for less than this.
    private const long MinWorkPerThread = 1 << 20;

    // Keeps the sums in range, whatever sizes a damaged archive claims.
    private const long MaxWork = 1L << 40;

    /// <summary>Returns the items for each thread. One share means that they have to be extracted one after another.</summary>
    /// <param name="items">What to extract or test, in the order of the archive.</param>
    /// <param name="format">The format of the archive.</param>
    /// <param name="hasPassword">True if a password is set.</param>
    /// <param name="destination">Full path of the target folder, or null to test without writing.</param>
    /// <param name="options">Number of threads, and what to do with existing files.</param>
    /// <param name="placement">Where the items go.</param>
    public static IReadOnlyList<ArchiveEntry>[] Divide(IReadOnlyList<ArchiveEntry> items, ArchiveFormat format, bool hasPassword,
        string? destination, ExtractOptions options, ExtractPlacement placement)
    {
        // In other formats files can share a block, so every copy would have to unpack the same data.
        if (format.Name != "zip")
        {
            return [items];
        }

        ArchiveEntry[] files = [.. items.Where(e => !e.IsDirectory)];
        int count = Math.Min(files.Length, options.Threads
            ?? (int)Math.Min(Math.Min(MaxThreads, Environment.ProcessorCount), 1 + files.Sum(Work) / MinWorkPerThread));

        // Without a password, the run stops at the first encrypted file. What was written by then should not depend on luck.
        if (count < 2
            || !files.All(HasSmallMemory)
            || (!hasPassword && files.Any(e => e.IsEncrypted))
            || (destination is not null && !AreIndependent(items, destination, options, placement)))
        {
            return [items];
        }

        // The largest files first, each to the thread with the least work. Folders cost next to nothing.
        List<ArchiveEntry>[] shares = [.. Enumerable.Range(0, count).Select(_ => new List<ArchiveEntry>())];
        shares[0].AddRange(items.Where(e => e.IsDirectory));
        var queue = new PriorityQueue<int, long>(Enumerable.Range(0, count).Select(i => (i, 0L)));
        foreach (ArchiveEntry file in files.OrderByDescending(Work))
        {
            queue.TryDequeue(out int share, out long work);
            shares[share].Add(file);
            queue.Enqueue(share, work + Work(file));
        }

        return shares;
    }

    private static long Work(ArchiveEntry file) => Math.Clamp(file.Size ?? 0, 0, MaxWork) + WorkPerFile;

    /// <summary>
    /// True for methods that need at most a few megabytes. With others the archive chooses how much, up to gigabytes, and every
    /// thread would need that.
    /// </summary>
    private static bool HasSmallMemory(ArchiveEntry file) =>
        // Such as "Deflate", "Deflate:Maximum" or "AES-256 Deflate".
        file.Method?.Split(' ')[^1].Split(':')[0] is "Store" or "Deflate" or "Deflate64" or "BZip2";

    /// <summary>True if the result is the same in any order: no two items want the same place, and no question has to be asked.</summary>
    private static bool AreIndependent(IReadOnlyList<ArchiveEntry> items, string destination, ExtractOptions options, ExtractPlacement placement)
    {
        // Many disks see upper and lower case, or two ways to write an accent, as the same name.
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> foldersBySpan = folders.GetAlternateLookup<ReadOnlySpan<char>>();
        bool needsFreePlace = options.Overwrite is not (OverwriteMode.Skip or OverwriteMode.Overwrite);
        foreach (ArchiveEntry item in items)
        {
            if (SafePath.Split(item.Path, OperatingSystem.IsWindows()) is not { Length: > 0 } segments
                || placement.Place(segments, item.IsDirectory) is not { } placed)
            {
                continue;
            }

            string path;
            try
            {
                path = string.Join('/', placed).Normalize();
            }
            catch (ArgumentException)
            {
                // Not valid Unicode, so there is no way to tell what the disk makes of it.
                return false;
            }

            if (item.IsDirectory)
            {
                folders.Add(path);
            }
            else if (!files.Add(path) || (needsFreePlace && Path.Exists(Path.Combine([destination, .. placed]))))
            {
                return false;
            }

            for (int end = path.LastIndexOf('/'); end > 0 && foldersBySpan.Add(path.AsSpan(0, end)); end = path.LastIndexOf('/', end - 1))
            {
            }
        }

        return !files.Overlaps(folders);
    }
}