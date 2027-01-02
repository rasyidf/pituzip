using System.Globalization;

using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Models;

/// <summary>One line of the details sidebar.</summary>
/// <param name="Label">What it is.</param>
/// <param name="Value">The value for display.</param>
public sealed record DetailRow(string Label, string Value);

/// <summary>Picture at the top of the details sidebar.</summary>
public enum DetailIcon
{
    /// <summary>A file.</summary>
    File,

    /// <summary>A folder.</summary>
    Folder,

    /// <summary>An archive.</summary>
    Archive,

    /// <summary>Several items.</summary>
    Several,
}

/// <summary>Content of the details sidebar.</summary>
/// <param name="Name">Name of the item, or how many are selected.</param>
/// <param name="Kind">Short type label.</param>
/// <param name="Icon">Picture to show.</param>
/// <param name="Rows">The details; lines without a value are left out.</param>
public sealed record ItemDetails(string Name, string Kind, DetailIcon Icon, IReadOnlyList<DetailRow> Rows)
{
    // A comment can be as long as its author likes, and the whole text would be laid out at once.
    private const int MaxComment = 10_000;

    /// <summary>The comment stored in the archive or with the item, or null.</summary>
    public string? Comment { get; init; }

    /// <summary>True if there is a comment to show.</summary>
    public bool HasComment => Comment is not null;

    /// <summary>Kind of item, for the picture.</summary>
    public FileKind FileKind => Icon switch
    {
        DetailIcon.Folder => FileKind.Folder,
        DetailIcon.Archive => FileKind.Archive,
        DetailIcon.Several => FileKind.Several,
        _ => FileKinds.Of(Name),
    };

    /// <summary>True for a folder.</summary>
    public bool IsFolder => Icon == DetailIcon.Folder;

    /// <summary>True for an archive.</summary>
    public bool IsArchive => Icon == DetailIcon.Archive;

    /// <summary>True for a file.</summary>
    public bool IsFile => Icon == DetailIcon.File;

    /// <summary>True for several items.</summary>
    public bool IsSeveral => Icon == DetailIcon.Several;

    /// <summary>Describes the selected items of an open archive, or the archive itself if nothing is selected.</summary>
    /// <param name="archive">The open archive.</param>
    /// <param name="root">Its root folder.</param>
    /// <param name="selection">The selected items.</param>
    /// <param name="container">The archive file it was unpacked from, if it was inside another one.</param>
    /// <param name="encryption">Name of the encryption around it, if it came out of an encrypted file.</param>
    /// <param name="encryptedFile">The encrypted file, if the archive is its decrypted copy.</param>
    /// <param name="server">Name of the server, if it is from a link.</param>
    public static ItemDetails Of(SevenZipArchive archive, ArchiveNode root, IReadOnlyList<ArchiveNode> selection, string? container = null,
        string? encryption = null, string? encryptedFile = null, string? server = null) => selection switch
        {
            [] => OfArchive(archive, root, container, encryption, encryptedFile, server),
            [var node] => OfNode(node, HasOwnPackedSizes(archive)),
            _ => new ItemDetails(Tr.Count("common.count.items", selection.Count), Tr.Get("details.kinds.selection"), DetailIcon.Several, CreateRows(
                (Tr.Get("details.labels.contains"), Contents(selection)),
                (Tr.Get("common.labels.size"), Bytes(selection.Sum(n => n.Size ?? 0))))),
        };

    /// <summary>Describes the selected items on disk, or the shown folder if nothing is selected.</summary>
    public static ItemDetails Of(string folder, IReadOnlyList<DiskItem> items, IReadOnlyList<DiskItem> selection)
    {
        if (selection is [var item])
        {
            return new ItemDetails(item.Name, item.IsDirectory ? Tr.Get("common.kinds.folder") : FileKindText(item.Name),
                item.IsDirectory ? DetailIcon.Folder : item.IsArchive ? DetailIcon.Archive : DetailIcon.File, CreateRows(
                    (Tr.Get("common.labels.size"), Bytes(item.Size)),
                    (Tr.Get("common.labels.modified"), Time(item.ModifiedUtc)),
                    (Tr.Get("details.labels.location"), Path.GetDirectoryName(item.Path))));
        }

        IReadOnlyList<DiskItem> shown = selection.Count == 0 ? items : selection;
        int folders = shown.Count(i => i.IsDirectory);
        long size = shown.Sum(i => i.Size ?? 0);
        DetailRow[] rows = CreateRows(
            (Tr.Get("details.labels.contains"), Contents(shown.Count - folders, folders)),
            (folders == 0 ? Tr.Get("common.labels.size") : Tr.Get("details.labels.filesSize"), shown.Count > folders ? Bytes(size) : null),
            (Tr.Get("details.labels.location"), selection.Count == 0 ? folder : null));
        return selection.Count == 0
            ? new ItemDetails(Path.GetFileName(folder) is { Length: > 0 } name ? name : folder, Tr.Get("common.kinds.folder"), DetailIcon.Folder, rows)
            : new ItemDetails(Tr.Count("common.count.items", selection.Count), Tr.Get("details.kinds.selection"), DetailIcon.Several, rows);
    }

    private static ItemDetails OfArchive(SevenZipArchive archive, ArchiveNode root, string? container, string? encryption,
        string? encryptedFile, string? server)
    {
        var file = new FileInfo(encryptedFile ?? archive.FilePath);
        long? packed = server is not null ? archive.FileSize : !file.Exists ? null : encryptedFile is null ? archive.FileSize : file.Length;
        string[] methods = [.. archive.Entries.Select(e => e.Method).OfType<string>()
            .Select(m => m.Split(' ')[0].Split(':')[0]).Where(m => m.Length > 0).Distinct().Take(4)];
        return new ItemDetails(root.Name, Tr.Get("details.kinds.archive", archive.Format.Name), DetailIcon.Archive, CreateRows(
            (Tr.Get("details.labels.contains"), Contents([root])),
            (Tr.Get("details.labels.unpackedSize"), Bytes(root.Size ?? 0)),
            (Tr.Get("details.labels.archiveSize"), Bytes(packed)),
            (Tr.Get("details.labels.ratio"), Ratio(packed, root.Size)),
            (Tr.Get("common.labels.method"), string.Join(", ", methods)),
            (Tr.Get("common.labels.encryption"), encryption is not null ? Tr.Get("details.values.encryptedWith", encryption) : archive.IsEncrypted ? Tr.Get("common.states.encrypted") : Tr.Get("details.values.notEncrypted")),
            (Tr.Get("common.labels.modified"), file.Exists && container is null && server is null ? Time(file.LastWriteTimeUtc) : null),
            (Tr.Get("details.labels.editing"), archive.CanEdit && container is null && encryption is null && server is null ? null : archive.HasErrors ? Tr.Get("details.values.readOnlyDamaged") : Tr.Get("common.states.readOnly")),
            (Tr.Get("details.labels.inside"), container),
            (Tr.Get("details.labels.location"), container is null ? server ?? Path.GetDirectoryName(file.FullName) : null)))
        {
            Comment = ShortComment(archive.Comment),
        };
    }

    private static ItemDetails OfNode(ArchiveNode node, bool showPacked)
    {
        ArchiveEntry? entry = node.Entry;
        long? packed = showPacked && !node.IsDirectory ? entry?.PackedSize : null;
        return new ItemDetails(node.Name, node.KindText, node.IsDirectory ? DetailIcon.Folder : DetailIcon.File, CreateRows(
            (Tr.Get("details.labels.contains"), node.IsDirectory ? Contents([node]) : null),
            (Tr.Get("common.labels.size"), Bytes(node.Size)),
            (Tr.Get("details.labels.packedSize"), Bytes(packed)),
            (Tr.Get("details.labels.ratio"), Ratio(packed, node.Size)),
            (Tr.Get("common.labels.modified"), node.ModifiedUtc is { } modified ? Time(modified) : null),
            (Tr.Get("common.labels.method"), node.IsDirectory ? null : entry?.Method),
            ("CRC-32", node.IsDirectory ? null : entry?.Crc?.ToString("X8", CultureInfo.InvariantCulture)),
            (Tr.Get("common.labels.encryption"), node.IsEncrypted ? Tr.Get("common.states.encrypted") : null),
            (Tr.Get("common.labels.permissions"), entry?.UnixMode is { } mode ? UnixPermissions.Format(mode) : null),
            (Tr.Get("details.labels.path"), node.FullPath)))
        {
            Comment = ShortComment(entry?.Comment),
        };
    }

    private static string? ShortComment(string? comment) => string.IsNullOrWhiteSpace(comment) ? null
        : comment.Trim() is var text && text.Length > MaxComment ? text[..MaxComment] + "…" : text;

    /// <summary>
    /// In a solid archive one item carries the packed size of its whole block, which would be misleading.
    /// </summary>
    internal static bool HasOwnPackedSizes(SevenZipArchive archive) =>
        archive.Entries.All(e => e.IsDirectory || e.Size is null or 0 || e.PackedSize is not null);

    internal static DetailRow[] CreateRows(params ReadOnlySpan<(string Label, string? Value)> rows)
    {
        var result = new List<DetailRow>();
        foreach ((string label, string? value) in rows)
        {
            if (!string.IsNullOrEmpty(value))
            {
                result.Add(new DetailRow(label, value));
            }
        }

        return [.. result];
    }

    private static string Contents(IReadOnlyList<ArchiveNode> nodes)
    {
        int files = nodes.Sum(n => n.FileCount);

        // A single folder is described by what is in it, so it does not count itself.
        int folders = nodes.Sum(n => n.SelfAndDescendants().Count(d => d.IsDirectory)) - (nodes is [{ IsDirectory: true }] ? 1 : 0);
        return Contents(files, folders);
    }

    internal static string Contents(int files, int folders)
    {
        string fileText = Tr.Count("common.count.files", files);
        string folderText = Tr.Count("common.count.folders", folders);
        return folders == 0 ? fileText : files == 0 ? folderText : $"{fileText}, {folderText}";
    }

    internal static string? Bytes(long? size) => size switch
    {
        null => null,
        < 1024 => ArchiveNode.FormatSize(size),
        _ => Tr.Get("details.values.bytes", ArchiveNode.FormatSize(size), size),
    };

    // Left out for tiny files, where the overhead makes the archive larger.
    private static string? Ratio(long? packed, long? size) =>
        packed is { } p && size is > 0 and { } s && p <= s ? Tr.Get("details.values.ofOriginal", ((double)p / s).ToString("P0", CultureInfo.CurrentCulture)) : null;

    internal static string Time(DateTime utc) => utc.ToLocalTime().ToString("G", CultureInfo.CurrentCulture);

    private static string FileKindText(string name) =>
        Path.GetExtension(name) is { Length: > 1 } extension ? Tr.Get("common.kinds.typedFile", extension[1..].ToUpperInvariant()) : Tr.Get("common.kinds.file");
}