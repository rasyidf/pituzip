using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Models;

/// <summary>Lines of the properties that belong together.</summary>
/// <param name="Title">Heading.</param>
/// <param name="Rows">The lines, at least one.</param>
public sealed record PropertyGroup(string Title, IReadOnlyList<DetailRow> Rows);

/// <summary>Everything the app knows about an item, an archive or a selection, for the properties window.</summary>
/// <param name="Name">Name of the item, or how many there are.</param>
/// <param name="Kind">Short type label.</param>
/// <param name="FileKind">Kind of item, for the picture.</param>
/// <param name="Groups">The lines.</param>
public sealed record ItemProperties(string Name, string Kind, FileKind FileKind, IReadOnlyList<PropertyGroup> Groups)
{
    /// <summary>The comment, or null.</summary>
    public string? Comment { get; init; }

    /// <summary>True if there is a comment to show.</summary>
    public bool HasComment => Comment is not null;

    /// <summary>All lines as text, for the clipboard.</summary>
    public string Text => string.Join(Environment.NewLine,
    [
        Name, Kind,
        .. Groups.SelectMany(g => g.Rows.Select(r => $"{r.Label}: {r.Value}").Prepend(g.Title).Prepend(string.Empty)),
        .. Comment is null ? (IEnumerable<string>)[] : [string.Empty, Tr.Get("details.labels.comment"), Comment],
    ]);

    /// <summary>Describes an archive.</summary>
    /// <param name="archive">The open archive.</param>
    /// <param name="root">Its root folder.</param>
    /// <param name="details">What the sidebar says about it.</param>
    public static ItemProperties OfArchive(SevenZipArchive archive, ArchiveNode root, ItemDetails details)
    {
        ArchiveNode[] files = [.. root.SelfAndDescendants().Where(n => !n.IsDirectory)];
        DateTime[] dates = [.. files.Select(f => f.ModifiedUtc).OfType<DateTime>().Order()];
        ArchiveNode? largest = files.MaxBy(f => f.Size ?? 0);
        int encrypted = files.Count(f => f.IsEncrypted);
        return Create(details,
            new PropertyGroup(Tr.Get("dialogs.properties.groups.archive"), Take(details, Tr.Get("details.labels.location"), Tr.Get("details.labels.inside"), Tr.Get("details.labels.archiveSize"), Tr.Get("common.labels.modified"), Tr.Get("details.labels.editing"))),
            new PropertyGroup(Tr.Get("dialogs.properties.groups.content"), [.. Take(details, Tr.Get("details.labels.contains"), "Unpacked size"), .. ItemDetails.CreateRows(
                (Tr.Get("dialogs.properties.labels.largestFile"), largest is null ? null : $"{largest.FullPath} ({ArchiveNode.FormatSize(largest.Size)})"),
                (Tr.Get("dialogs.properties.labels.oldestFile"), dates.Length == 0 ? null : ItemDetails.Time(dates[0])),
                (Tr.Get("dialogs.properties.labels.newestFile"), dates.Length == 0 ? null : ItemDetails.Time(dates[^1])))]),
            new PropertyGroup(Tr.Get("dialogs.properties.groups.compression"), [.. ItemDetails.CreateRows((Tr.Get("common.labels.format"), archive.Format.Name)), .. Take(details, Tr.Get("common.labels.method"), Tr.Get("details.labels.ratio"))]),
            new PropertyGroup(Tr.Get("common.groups.protection"), [.. Take(details, Tr.Get("common.labels.encryption")), .. ItemDetails.CreateRows(
                (Tr.Get("dialogs.properties.labels.encryptedFiles"), encrypted == 0 ? null : Tr.Get("dialogs.properties.values.countOf", encrypted, files.Length)))]));
    }

    /// <summary>Describes items in an archive.</summary>
    /// <param name="details">What the sidebar says about them.</param>
    public static ItemProperties OfItems(ItemDetails details) => Create(details,
        new PropertyGroup(Tr.Get("common.groups.general"), Take(details, Tr.Get("details.labels.path"), Tr.Get("details.labels.contains"), "Size", Tr.Get("common.labels.modified"), Tr.Get("common.labels.permissions"))),
        new PropertyGroup(Tr.Get("dialogs.properties.groups.compression"), Take(details, Tr.Get("details.labels.packedSize"), Tr.Get("details.labels.ratio"), Tr.Get("common.labels.method"))),
        new PropertyGroup(Tr.Get("common.groups.protection"), Take(details, "CRC-32", Tr.Get("common.labels.encryption"))));

    /// <summary>Describes files and folders on disk.</summary>
    /// <param name="details">What the sidebar says about them.</param>
    /// <param name="path">The item if it is just one.</param>
    /// <param name="content">Files in all of them, with those in folders, and their size. Null for a single file.</param>
    public static ItemProperties OfDisk(ItemDetails details, string? path, (int Files, long Size)? content)
    {
        IReadOnlyList<DetailRow> general = content is { } all
            ? ItemDetails.CreateRows((Tr.Get("details.labels.contains"), ItemDetails.Contents(all.Files, 0)), (Tr.Get("common.labels.size"), ItemDetails.Bytes(all.Size)))
            : Take(details, Tr.Get("common.labels.size"));
        FileSystemInfo? info = path is null ? null : Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        if (info is not { Exists: true })
        {
            return Create(details, new PropertyGroup(Tr.Get("common.groups.general"), [.. Take(details, Tr.Get("details.labels.location")), .. general]));
        }

        bool isHidden = info.Name.StartsWith('.') || info.Attributes.HasFlag(FileAttributes.Hidden);
        return Create(details,
            new PropertyGroup(Tr.Get("common.groups.general"), [.. ItemDetails.CreateRows((Tr.Get("details.labels.location"), Path.GetDirectoryName(info.FullName))), .. general]),
            new PropertyGroup(Tr.Get("dialogs.properties.groups.dates"), ItemDetails.CreateRows(
                (Tr.Get("dialogs.properties.labels.created"), ItemDetails.Time(info.CreationTimeUtc)),
                (Tr.Get("common.labels.modified"), ItemDetails.Time(info.LastWriteTimeUtc)))),
            new PropertyGroup(Tr.Get("dialogs.properties.groups.access"), ItemDetails.CreateRows(
                (Tr.Get("common.labels.permissions"), OperatingSystem.IsWindows() ? null : UnixPermissions.Format(info.UnixFileMode)),
                (Tr.Get("common.states.readOnly"), info.Attributes.HasFlag(FileAttributes.ReadOnly) ? Tr.Get("common.values.yes") : Tr.Get("common.values.no")),
                (Tr.Get("dialogs.properties.labels.hidden"), isHidden ? Tr.Get("common.values.yes") : Tr.Get("common.values.no")),
                (Tr.Get("dialogs.properties.labels.linkTo"), info.LinkTarget))));
    }

    private static ItemProperties Create(ItemDetails details, params ReadOnlySpan<PropertyGroup> groups)
    {
        var filled = new List<PropertyGroup>();
        foreach (PropertyGroup group in groups)
        {
            if (group.Rows.Count > 0)
            {
                filled.Add(group);
            }
        }

        return new ItemProperties(details.Name, details.Kind, details.FileKind, filled) { Comment = details.Comment };
    }

    private static DetailRow[] Take(ItemDetails details, params string[] labels) =>
        [.. labels.Select(l => details.Rows.FirstOrDefault(r => r.Label == l)).OfType<DetailRow>()];
}