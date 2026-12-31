namespace PituZip.Engine;

/// <summary>A file or folder on disk that can be added to an archive.</summary>
/// <param name="ArchivePath">Path it gets in the archive, with '/' separators.</param>
/// <param name="DiskPath">Full path on disk.</param>
/// <param name="IsDirectory">True for folders.</param>
/// <param name="Size">Size in bytes when scanned.</param>
/// <param name="ModifiedUtc">Last modified time in UTC.</param>
/// <param name="Attributes">Windows attributes.</param>
/// <param name="UnixMode">Unix permission bits; null on Windows.</param>
public sealed record SourceItem(string ArchivePath, string DiskPath, bool IsDirectory, long Size, DateTime ModifiedUtc,
    FileAttributes Attributes, UnixFileMode? UnixMode);

/// <summary>The files and folders found under a set of paths.</summary>
/// <param name="Items">Everything that can be added; folders come before their content.</param>
/// <param name="Issues">What was left out: links and unreadable folders.</param>
public sealed record SourceScan(IReadOnlyList<SourceItem> Items, IReadOnlyList<EntryIssue> Issues)
{
    /// <summary>Lists files, and folders with all their content. Links are never followed.</summary>
    /// <param name="paths">Files and folders on disk.</param>
    /// <param name="targetFolder">Folder in the archive to place them in, or empty for the top level.</param>
    /// <param name="exclude">A file to leave out, such as the archive being written.</param>
    /// <param name="cancellationToken">Stops the scan.</param>
    public static SourceScan Run(IEnumerable<string> paths, string targetFolder = "", string? exclude = null,
        CancellationToken cancellationToken = default)
    {
        exclude = exclude is null ? null : Path.GetFullPath(exclude);
        string prefix = targetFolder.Length == 0 ? "" : targetFolder.TrimEnd('/') + "/";
        var items = new List<SourceItem>();
        var issues = new List<EntryIssue>();
        var pending = new Stack<(string Disk, string Archive)>();
        foreach (string path in paths.Reverse())
        {
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            string name = Path.GetFileName(full);
            if (name.Length == 0)
            {
                issues.Add(new EntryIssue(path, EntryStatus.UnsafePath, Tr.Get("errors.engine.wholeDrive")));
                continue;
            }

            pending.Push((full, prefix + name));
        }

        while (pending.TryPop(out (string Disk, string Archive) next))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (next.Disk == exclude)
            {
                continue;
            }

            try
            {
                Visit(next.Disk, next.Archive, items, issues, pending);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                issues.Add(new EntryIssue(next.Disk, EntryStatus.ReadError, e.Message));
            }
        }

        return new SourceScan(items, issues);
    }

    private static void Visit(string disk, string archive, List<SourceItem> items, List<EntryIssue> issues,
        Stack<(string, string)> pending)
    {
        // One object for everything, also for a folder: it asks the disk once and keeps the answer.
        var info = new FileInfo(disk);
        FileAttributes attributes = info.Attributes;
        if (attributes == (FileAttributes)(-1))
        {
            // Not there. This says so with the right exception.
            attributes = File.GetAttributes(disk);
        }

        bool isDirectory = attributes.HasFlag(FileAttributes.Directory);
        if (info.IsLink)
        {
            issues.Add(new EntryIssue(disk, EntryStatus.LinkSkipped));
            return;
        }

        UnixFileMode? mode = OperatingSystem.IsWindows() ? null : info.UnixFileMode;
        long size = isDirectory ? 0 : info.Length;
        items.Add(new SourceItem(archive, disk, isDirectory, size, info.LastWriteTimeUtc, attributes, mode));
        if (isDirectory)
        {
            foreach (string child in Directory.GetFileSystemEntries(disk).OrderDescending(StringComparer.Ordinal))
            {
                pending.Push((child, $"{archive}/{Path.GetFileName(child)}"));
            }
        }
    }
}