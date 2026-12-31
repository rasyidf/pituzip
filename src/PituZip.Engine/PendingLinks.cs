namespace PituZip.Engine;

/// <summary>
/// The symbolic links of an archive, which are created after everything else is extracted. Until then nothing can be written
/// through one of them, in whatever order the archive lists its items.
/// </summary>
/// <param name="destination">Full path of the target folder.</param>
/// <param name="options">What to do with existing files.</param>
internal sealed class PendingLinks(string destination, ExtractOptions options)
{
    private readonly Lock _lock = new();
    private readonly List<(ArchiveEntry Entry, string[] Segments, string Target)> _links = [];

    /// <summary>Remembers a link. Can be called from several threads.</summary>
    /// <param name="entry">The item of the archive.</param>
    /// <param name="segments">Its place below the destination.</param>
    /// <param name="target">Where it leads, as stored in the archive.</param>
    public void Add(ArchiveEntry entry, string[] segments, string target)
    {
        lock (_lock)
        {
            _links.Add((entry, segments, target));
        }
    }

    /// <summary>Creates the links that stay inside the destination, and adds the outcome to that of the files.</summary>
    /// <param name="files">The outcome so far.</param>
    /// <param name="cancellationToken">Stops between two links.</param>
    public OperationSummary Create(OperationSummary files, CancellationToken cancellationToken)
    {
        if (_links.Count == 0)
        {
            return files;
        }

        var issues = new List<EntryIssue>(files.Issues);
        int created = 0;
        foreach ((ArchiveEntry entry, string[] segments, string target) in _links.OrderBy(l => l.Entry.Index))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Create(entry, segments, target) is { } issue)
            {
                issues.Add(issue);
            }
            else
            {
                created++;
            }
        }

        return files with { SucceededCount = files.SucceededCount + created, Issues = [.. issues.OrderBy(i => i.Entry?.Index)] };
    }

    private EntryIssue? Create(ArchiveEntry entry, string[] segments, string target)
    {
        string[] folders = segments[..^1];
        if (!SafePath.StaysInside(folders.Length, target, OperatingSystem.IsWindows()))
        {
            return new EntryIssue(entry.Path, EntryStatus.LinkSkipped, Tr.Get("errors.items.linkOutside"), entry);
        }

        if (SafePath.CrossesLink(destination, folders))
        {
            return new EntryIssue(entry.Path, EntryStatus.UnsafePath, Tr.Get("errors.items.linkOnTheWay"), entry);
        }

        string path = Path.Combine([destination, .. segments]);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return Place(entry, path, target) ? null : new EntryIssue(entry.Path, EntryStatus.AlreadyExists, null, entry);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Windows only lets administrators and developers create links, and some disks cannot hold any.
            return new EntryIssue(entry.Path, EntryStatus.LinkSkipped, e.Message, entry);
        }
    }

    /// <summary>Creates a link. Returns false if its name is taken and what is there stays.</summary>
    private bool Place(ArchiveEntry entry, string path, string target)
    {
        var existing = new FileInfo(path);
        bool isTaken = existing.IsLink || Path.Exists(path);
        OverwriteMode overwrite = options.Overwrite;
        if (isTaken && overwrite == OverwriteMode.Ask)
        {
            overwrite = options.Ask is null ? OverwriteMode.Skip
                : options.Ask(new OverwriteQuestion(path, entry)) ?? throw new OperationCanceledException();
        }

        if (!isTaken)
        {
            CreateLink(path, target, entry.ModifiedUtc);
            return true;
        }

        if (overwrite == OverwriteMode.Rename)
        {
            CreateLink(PendingFile.FindFreeName(path), target, entry.ModifiedUtc);
            return true;
        }

        // A link never takes the place of a real folder.
        if (overwrite is not (OverwriteMode.Overwrite or OverwriteMode.RenameExisting) || (!existing.IsLink && Directory.Exists(path)))
        {
            return false;
        }

        // What is there only goes once the link exists, as creating it can fail.
        string aside = overwrite == OverwriteMode.RenameExisting ? PendingFile.FindFreeName(path)
            : Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.7zpart");
        Move(path, aside);
        try
        {
            CreateLink(path, target, entry.ModifiedUtc);
        }
        catch
        {
            Move(aside, path);
            throw;
        }

        if (overwrite == OverwriteMode.Overwrite)
        {
            Delete(aside);
        }

        return true;
    }

    private static void CreateLink(string path, string target, DateTime? modified)
    {
        // Windows has one kind of link for files and another for folders.
        if (OperatingSystem.IsWindows() && Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, target)))
        {
            Directory.CreateSymbolicLink(path, target.Replace('/', '\\'));
        }
        else
        {
            File.CreateSymbolicLink(path, OperatingSystem.IsWindows() ? target.Replace('/', '\\') : target);
        }

        // On Windows this would change the file at the other end.
        if (modified is { } time && !OperatingSystem.IsWindows())
        {
            try
            {
                File.SetLastWriteTimeUtc(path, time);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Not every disk keeps a time for links.
            }
        }
    }

    private static void Move(string from, string to)
    {
        if (OperatingSystem.IsWindows() && Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }
    }

    private static void Delete(string path)
    {
        // Only a link to a folder can be a folder here, and this removes the link alone.
        if (OperatingSystem.IsWindows() && Directory.Exists(path))
        {
            Directory.Delete(path);
        }
        else
        {
            File.Delete(path);
        }
    }
}