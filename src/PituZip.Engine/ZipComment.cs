using System.Buffers.Binary;
using System.Text;

namespace PituZip.Engine;

/// <summary>The comment of a zip file. It is the last thing in the file, after the record that ends the list of items.</summary>
public static class ZipComment
{
    private const int RecordLength = 22;
    private const int LengthPosition = 20;

    /// <summary>Explains why a text cannot be a comment, or returns null if it can.</summary>
    /// <param name="comment">The text.</param>
    public static string? Check(string comment) =>
        Encoding.UTF8.GetByteCount(comment) > ushort.MaxValue ? Tr.Get("errors.engine.commentTooLong", ushort.MaxValue / 1024) : null;

    /// <summary>Reads the bytes of the comment. Returns null if this is not the end of a zip file.</summary>
    internal static byte[]? Read(Stream file)
    {
        byte[] end = ReadEnd(file);
        return FindRecord(end) is { } start ? end[(start + RecordLength)..] : null;
    }

    /// <summary>Replaces the comment at the end of a zip file, as UTF-8. An empty one removes it.</summary>
    /// <exception cref="SevenZipException">The comment is too long, or the file does not end like a zip file.</exception>
    internal static void Write(Stream file, string comment)
    {
        if (Check(comment) is { } problem)
        {
            throw new SevenZipException(problem);
        }

        byte[] end = ReadEnd(file);
        if (FindRecord(end) is not { } start)
        {
            throw new SevenZipException(Tr.Get("errors.engine.notEditable"));
        }

        byte[] text = Encoding.UTF8.GetBytes(comment);
        var length = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(length, (ushort)text.Length);
        long record = file.Length - end.Length + start;
        file.Position = record + LengthPosition;
        file.Write(length);
        file.Write(text);
        file.SetLength(record + RecordLength + text.Length);
    }

    private static byte[] ReadEnd(Stream file)
    {
        var end = new byte[Math.Min(file.Length, RecordLength + ushort.MaxValue)];
        file.Position = file.Length - end.Length;
        file.ReadExactly(end);
        return end;
    }

    /// <summary>Finds the record whose comment ends exactly with the file.</summary>
    private static int? FindRecord(byte[] end)
    {
        for (int start = end.Length - RecordLength; start >= 0; start--)
        {
            ReadOnlySpan<byte> record = end.AsSpan(start);
            if (record.StartsWith("PK\x05\x06"u8) && BinaryPrimitives.ReadUInt16LittleEndian(record[LengthPosition..]) == record.Length - RecordLength)
            {
                return start;
            }
        }

        return null;
    }
}