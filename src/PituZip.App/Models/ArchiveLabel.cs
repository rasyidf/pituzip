namespace PituZip.App.Models;

/// <summary>What the icon of a common archive format says.</summary>
/// <param name="Text">Name of the format.</param>
/// <param name="ShortText">One or two letters for small icons.</param>
/// <param name="Brush">Key of the color behind the letters.</param>
public sealed record ArchiveLabel(string Text, string ShortText, string Brush)
{
    private static readonly ArchiveLabel Gzip = new("GZ", "G", "GzipIconBrush");
    private static readonly ArchiveLabel Xz = new("XZ", "X", "XzIconBrush");
    private static readonly ArchiveLabel Bzip2 = new("BZ2", "B", "Bzip2IconBrush");
    private static readonly ArchiveLabel Zstd = new("ZST", "Zs", "ZstdIconBrush");

    private static readonly Dictionary<string, ArchiveLabel> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".zip"] = new("ZIP", "Z", "ZipIconBrush"),
        [".7z"] = new("7Z", "7z", "SevenZipIconBrush"),
        [".rar"] = new("RAR", "R", "RarIconBrush"),
        [".tar"] = new("TAR", "T", "TarIconBrush"),
        [".gz"] = Gzip,
        [".tgz"] = Gzip,
        [".xz"] = Xz,
        [".txz"] = Xz,
        [".bz2"] = Bzip2,
        [".tbz2"] = Bzip2,
        [".zst"] = Zstd,
        [".tzst"] = Zstd,
    };

    /// <summary>The label for a file name, or null if the format has none.</summary>
    /// <param name="name">File name.</param>
    public static ArchiveLabel? Of(string? name) => ByExtension.GetValueOrDefault(Path.GetExtension(name) ?? string.Empty);
}