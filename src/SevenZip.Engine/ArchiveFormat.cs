namespace SevenZip.Engine;

/// <summary>An archive format supported by the loaded engine.</summary>
public sealed class ArchiveFormat
{
    internal ArchiveFormat(Guid classId, string name, IReadOnlyList<string> extensions, bool canCreate,
        IReadOnlyList<byte[]> signatures, uint signatureOffset)
    {
        ClassId = classId;
        Name = name;
        Extensions = extensions;
        CanCreate = canCreate;
        Signatures = signatures;
        SignatureOffset = signatureOffset;
    }

    /// <summary>Format name as shown by 7-Zip, such as "7z" or "zip".</summary>
    public string Name { get; }

    /// <summary>File extensions without the leading dot.</summary>
    public IReadOnlyList<string> Extensions { get; }

    /// <summary>True if the engine can also write this format.</summary>
    public bool CanCreate { get; }

    /// <summary>True for the formats this library can create and edit with several files: 7z, zip and tar.</summary>
    public bool CanEdit => CanCreate && Profile is { CanEdit: true };

    /// <summary>True for the formats this library can create: those it can edit, wim, and gzip, bzip2 and xz for a single file.</summary>
    public bool CanWrite => CanCreate && Profile is not null;

    /// <summary>True for formats that compress one file and cannot hold more.</summary>
    public bool HoldsOneFile => Profile is { HoldsOneFile: true };

    /// <summary>What the format can do when written, or null if this library does not write it.</summary>
    public FormatProfile? Profile => FormatProfile.Find(Name);

    internal Guid ClassId { get; }
    internal IReadOnlyList<byte[]> Signatures { get; }
    internal uint SignatureOffset { get; }

    internal bool MatchesExtension(string path) =>
        Extensions.Contains(Path.GetExtension(path).TrimStart('.'), StringComparer.OrdinalIgnoreCase);

    internal bool MatchesSignature(Stream stream)
    {
        foreach (byte[] signature in Signatures)
        {
            var actual = new byte[signature.Length];
            stream.Position = SignatureOffset;
            if (stream.ReadAtLeast(actual, actual.Length, throwOnEndOfStream: false) == actual.Length
                && actual.AsSpan().SequenceEqual(signature))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Splits the engine's multi-signature blob: a length byte, then that many bytes, repeated.</summary>
    internal static List<byte[]> ParseMultiSignature(ReadOnlySpan<byte> data)
    {
        var result = new List<byte[]>();
        while (!data.IsEmpty)
        {
            int length = data[0];
            if (length == 0 || length >= data.Length)
            {
                break;
            }

            result.Add(data.Slice(1, length).ToArray());
            data = data[(length + 1)..];
        }

        return result;
    }
}