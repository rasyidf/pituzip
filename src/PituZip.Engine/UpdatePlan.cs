namespace PituZip.Engine;

/// <summary>One item of the archive to write: kept from the old archive, or read from disk.</summary>
/// <param name="Entry">The old item, or null if it comes from disk.</param>
/// <param name="NewPath">New path of a renamed old item.</param>
/// <param name="Source">The file or folder on disk.</param>
internal sealed record UpdateItem(ArchiveEntry? Entry, string? NewPath, SourceItem? Source);

/// <summary>The full content of the archive after an edit.</summary>
internal sealed record UpdatePlan(IReadOnlyList<UpdateItem> Items, IReadOnlyList<EntryIssue> Issues, bool HasChanges, int ChangeCount)
{
    /// <summary>Works out the new content and rejects changes that would make two items share a path.</summary>
    public static UpdatePlan Create(IReadOnlyList<ArchiveEntry> entries, ArchiveEdit edit)
    {
        var deleted = edit.Delete.Select(e => e.Index).ToHashSet();
        var renamed = edit.Rename.Where(r => !deleted.Contains(r.Key.Index)).ToDictionary(r => r.Key.Index, r => r.Value);
        var kept = new List<UpdateItem>();
        var modified = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
        var byPath = new Dictionary<string, (bool IsDirectory, bool IsNew)>(StringComparer.Ordinal);
        var parents = new HashSet<string>(StringComparer.Ordinal);
        foreach (ArchiveEntry entry in entries.Where(e => !deleted.Contains(e.Index)))
        {
            renamed.TryGetValue(entry.Index, out string? newPath);
            if (newPath is not null && SafePath.Split(newPath, OperatingSystem.IsWindows()) is null or { Length: 0 })
            {
                throw new SevenZipException(Tr.Get("errors.engine.invalidName", newPath));
            }

            string path = SafePath.Normalize(newPath ?? entry.Path);
            if (!byPath.TryAdd(path, (entry.IsDirectory, newPath is not null))
                && (newPath is not null || byPath[path].IsNew))
            {
                // Archives may already hold duplicates; only a rename must not create one.
                throw new SevenZipException(Tr.Get("errors.engine.nameInArchive", path));
            }

            modified[path] = entry.ModifiedUtc;
            AddParents(path, parents);
            kept.Add(new UpdateItem(entry, newPath, null));
        }

        var issues = new List<EntryIssue>();
        var added = new List<UpdateItem>();
        var replaced = new HashSet<string>(StringComparer.Ordinal);
        foreach (SourceItem source in edit.Add)
        {
            string path = SafePath.Normalize(source.ArchivePath);
            bool exists = byPath.TryGetValue(path, out (bool IsDirectory, bool IsNew) existing);
            if (exists && existing.IsDirectory && source.IsDirectory)
            {
                continue;
            }

            string? problem = (exists && existing.IsDirectory != source.IsDirectory)
                || (!source.IsDirectory && parents.Contains(path)) || HasFileAsParent(path, byPath)
                    ? Tr.Get("errors.engine.fileAndFolder")
                    : exists && (existing.IsNew || replaced.Contains(path)) ? Tr.Get("errors.engine.duplicateName") : null;
            if (problem is not null)
            {
                issues.Add(new EntryIssue(source.ArchivePath, EntryStatus.AlreadyExists, problem));
                continue;
            }

            if (exists && edit.OnlyNewer && !IsNewer(source, modified[path]))
            {
                continue;
            }

            if (exists)
            {
                replaced.Add(path);
            }

            byPath[path] = (source.IsDirectory, true);
            AddParents(path, parents);
            added.Add(new UpdateItem(null, null, source));
        }

        // Renamed items keep their data, so only untouched files with the same path are replaced.
        kept.RemoveAll(i => i.NewPath is null && replaced.Contains(SafePath.Normalize(i.Entry!.Path)));
        int changes = deleted.Count + renamed.Count + added.Count;
        return new UpdatePlan([.. kept, .. added], issues, changes > 0, changes);
    }

    /// <summary>Compares with the file in the archive. Zip files only store every second second, so a small difference means nothing.</summary>
    private static bool IsNewer(SourceItem source, DateTime? inArchive) =>
        inArchive is not { } old || source.ModifiedUtc - old > TimeSpan.FromSeconds(2);

    private static void AddParents(string path, HashSet<string> parents)
    {
        // Stops at the first known parent, whose own parents are known too.
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> bySpan = parents.GetAlternateLookup<ReadOnlySpan<char>>();
        for (int i = path.LastIndexOf('/'); i > 0 && bySpan.Add(path.AsSpan(0, i)); i = path.LastIndexOf('/', i - 1)) { }
    }

    private static bool HasFileAsParent(string path, Dictionary<string, (bool IsDirectory, bool IsNew)> byPath)
    {
        Dictionary<string, (bool IsDirectory, bool IsNew)>.AlternateLookup<ReadOnlySpan<char>> bySpan = byPath.GetAlternateLookup<ReadOnlySpan<char>>();
        for (int i = path.LastIndexOf('/'); i > 0; i = path.LastIndexOf('/', i - 1))
        {
            if (bySpan.TryGetValue(path.AsSpan(0, i), out (bool IsDirectory, bool IsNew) parent) && !parent.IsDirectory)
            {
                return true;
            }
        }

        return false;
    }
}