using System.IO.Hashing;
using System.Text;

namespace PituZip.Engine.Tests;

/// <summary>
/// Writes small RAR 5 files without compression, from the published format description. No free tool can
/// create RAR files, and this keeps binary samples out of the repository.
/// </summary>
internal static class RarBuilder
{
    private static readonly byte[] Signature = [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00];

    /// <summary>Writes one archive with the given files.</summary>
    public static void Write(string path, params (string Name, byte[] Content)[] files)
    {
        using FileStream output = File.Create(path);
        output.Write(Signature);
        WriteBlock(output, 1, 0, null, [0]);
        foreach ((string name, byte[] content) in files)
        {
            WriteFile(output, name, content, content.Length, Crc32.HashToUInt32(content), 0);
        }

        WriteBlock(output, 5, 0, null, [0]);
    }

    /// <summary>Writes an archive that only claims to be compressed. It can be listed, but not extracted.</summary>
    /// <param name="path">Where to write it.</param>
    /// <param name="compression">Version, method and size of the dictionary, as in the header of a file.</param>
    /// <param name="isSolid">True to say that the files are compressed together.</param>
    public static void WriteClaim(string path, ulong compression, bool isSolid = false)
    {
        using FileStream output = File.Create(path);
        output.Write(Signature);
        WriteBlock(output, 1, 0, null, [isSolid ? (byte)4 : (byte)0]);
        WriteFile(output, "a.txt", [1], 1, 0, 0, compression);
        WriteBlock(output, 5, 0, null, [0]);
    }

    /// <summary>Writes one file spread over several parts.</summary>
    public static void WriteParts(IReadOnlyList<string> paths, string name, byte[] content)
    {
        int size = (content.Length + paths.Count - 1) / paths.Count;
        for (int i = 0; i < paths.Count; i++)
        {
            bool isLast = i == paths.Count - 1;
            byte[] part = content[(i * size)..Math.Min(content.Length, (i + 1) * size)];
            using FileStream output = File.Create(paths[i]);
            output.Write(Signature);
            WriteBlock(output, 1, 0, null, i == 0 ? [1] : [3, (byte)i]);

            // Every part but the last has the checksum of its own piece; the last one that of the whole file.
            uint checksum = Crc32.HashToUInt32(isLast ? content : part);
            WriteFile(output, name, part, content.Length, checksum, (i > 0 ? 0x08UL : 0) | (isLast ? 0 : 0x10UL));
            WriteBlock(output, 5, 0, null, [isLast ? (byte)0 : (byte)1]);
        }
    }

    private static void WriteFile(Stream output, string name, byte[] data, int fullSize, uint checksum, ulong flags, ulong compression = 0)
    {
        var body = new MemoryStream();
        WriteNumber(body, 0x04); // Has a CRC-32.
        WriteNumber(body, (ulong)fullSize);
        WriteNumber(body, 0x81A4); // -rw-r--r--
        body.Write(BitConverter.GetBytes(checksum));
        WriteNumber(body, compression); // 0 is stored.
        WriteNumber(body, 1); // Made on Unix.
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        WriteNumber(body, (ulong)nameBytes.Length);
        body.Write(nameBytes);
        WriteBlock(output, 2, flags | 0x02, data, body.ToArray());
    }

    private static void WriteBlock(Stream output, ulong type, ulong flags, byte[]? data, byte[] body)
    {
        var header = new MemoryStream();
        WriteNumber(header, type);
        WriteNumber(header, flags);
        if (data is not null)
        {
            WriteNumber(header, (ulong)data.Length);
        }

        header.Write(body);
        var sized = new MemoryStream();
        WriteNumber(sized, (ulong)header.Length);
        header.WriteTo(sized);
        output.Write(BitConverter.GetBytes(Crc32.HashToUInt32(sized.ToArray())));
        sized.WriteTo(output);
        output.Write(data);
    }

    private static void WriteNumber(Stream output, ulong value)
    {
        for (; value > 0x7F; value >>= 7)
        {
            output.WriteByte((byte)(value | 0x80));
        }

        output.WriteByte((byte)value);
    }
}