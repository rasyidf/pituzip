namespace PituZip.Engine;

/// <summary>One item in an archive.</summary>
/// <param name="Index">Position in the archive; pass it to extract or test this item.</param>
/// <param name="Path">Path inside the archive, exactly as stored. It is not safe to use as a disk path.</param>
/// <param name="IsDirectory">True for folders.</param>
/// <param name="Size">Unpacked size in bytes, if the format records it.</param>
/// <param name="PackedSize">Packed size in bytes, if known. In solid archives only one item per block has it.</param>
/// <param name="ModifiedUtc">Last modified time in UTC, if recorded.</param>
/// <param name="IsEncrypted">True if a password is needed to extract the item.</param>
/// <param name="Crc">CRC-32 of the content, if recorded.</param>
/// <param name="Method">Compression method, such as "LZMA2:24".</param>
/// <param name="IsLink">True for symbolic and hard links.</param>
/// <param name="UnixMode">Unix permission bits, if recorded.</param>
public sealed record ArchiveEntry(
    int Index,
    string Path,
    bool IsDirectory,
    long? Size,
    long? PackedSize,
    DateTime? ModifiedUtc,
    bool IsEncrypted,
    uint? Crc,
    string? Method,
    bool IsLink,
    UnixFileMode? UnixMode)
{
    /// <summary>The comment stored with the item, or null.</summary>
    public string? Comment { get; init; }

    /// <summary>True for alternate streams and delete markers, which are not real files.</summary>
    internal bool IsSpecial { get; init; }

    /// <summary>True for symbolic links, which can be extracted. Hard links cannot.</summary>
    internal bool IsSymbolicLink { get; init; }

    /// <summary>Where the link leads, if the format lists that. In others, such as 7z and zip, it is the content of the item.</summary>
    internal string? LinkTarget { get; init; }
}