using System.Text;

using Avalonia;
using Avalonia.Media.Imaging;

using SevenZip.Engine;

using SkiaSharp;

namespace SevenZip.App.Models;

/// <summary>How a file is previewed.</summary>
public enum PreviewKind
{
    /// <summary>Lines of text.</summary>
    Text,

    /// <summary>A picture.</summary>
    Image,

    /// <summary>The files in an archive.</summary>
    Archive,

    /// <summary>The bytes as numbers and characters, for any other file.</summary>
    Bytes,

    /// <summary>Only an explanation why there is nothing to see.</summary>
    Message,
}

/// <summary>What the preview window shows of a file. No other program runs for it, and nothing in the file is executed.</summary>
/// <param name="Name">File name.</param>
/// <param name="Kind">How it is shown.</param>
/// <param name="Info">A short description, such as the size.</param>
public sealed record FilePreview(string Name, PreviewKind Kind, string Info)
{
    /// <summary>Longer texts are cut here.</summary>
    internal const int MaxTextBytes = 4 << 20;

    private const int MaxHexBytes = 256 << 10;
    private const int MaxLineLength = 2000;
    private const int BytesPerLine = 16;
    private const long MaxPixels = 100_000_000;
    private const int MaxImageWidth = 4096;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico" };

    /// <summary>The lines of a text or of the bytes.</summary>
    public IReadOnlyList<string> Lines { get; private init; } = [];

    /// <summary>The files in an archive.</summary>
    public IReadOnlyList<ArchiveNode> Files { get; private init; } = [];

    /// <summary>The picture, or null. Whoever shows it disposes it.</summary>
    public Bitmap? Image { get; private init; }

    /// <summary>Size of the picture in the file. <see cref="Image"/> is smaller if that is very large.</summary>
    public PixelSize PixelSize { get; private init; }

    /// <summary>Reads a file. Blocks, so run it off the UI thread.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="library">Opens archives.</param>
    /// <param name="cancellationToken">Stops reading an archive.</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static FilePreview Load(string path, Lazy<SevenZipLibrary> library, CancellationToken cancellationToken = default)
    {
        string name = Path.GetFileName(path);
        if (DiskItem.HasArchiveExtension(name) && LoadArchive(path, name, library.Value, cancellationToken) is { } archive)
        {
            return archive;
        }

        using FileStream stream = File.OpenRead(path);
        string size = ArchiveNode.FormatSize(stream.Length);
        if (stream.Length == 0)
        {
            return new FilePreview(name, PreviewKind.Message, Tr.Get("dialogs.preview.messages.empty"));
        }

        if (ImageExtensions.Contains(Path.GetExtension(name)) && LoadImage(stream, name, size) is { } image)
        {
            return image;
        }

        stream.Position = 0;
        byte[] start = new byte[Math.Min(stream.Length, MaxTextBytes)];
        start = start[..stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)];
        bool isCut = start.Length < stream.Length;
        if (Decode(start, isCut) is { } text)
        {
            return new FilePreview(name, PreviewKind.Text, isCut ? Tr.Get("dialogs.preview.facts.truncated", size) : size) { Lines = SplitLines(text) };
        }

        return new FilePreview(name, PreviewKind.Bytes, stream.Length > MaxHexBytes ? Tr.Get("dialogs.preview.facts.truncated", size) : size)
        {
            Lines = FormatBytes(start.AsSpan(0, Math.Min(start.Length, MaxHexBytes))),
        };
    }

    /// <summary>Reads bytes as text, or returns null if they do not look like it.</summary>
    /// <param name="bytes">The start of the file.</param>
    /// <param name="isCut">The bytes may end in the middle of a character.</param>
    internal static string? Decode(ReadOnlySpan<byte> bytes, bool isCut)
    {
        foreach (Encoding encoding in new Encoding[] { Encoding.UTF8, Encoding.UTF32, Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            if (bytes.StartsWith(encoding.Preamble))
            {
                return encoding.GetString(bytes[encoding.Preamble.Length..]);
            }
        }

        // Tab, line breaks, form feed and escape are common in texts. Other control characters are not.
        int controls = 0;
        foreach (byte value in bytes)
        {
            controls += value is < 32 and not (9 or 10 or 12 or 13 or 27) ? 1 : 0;
        }

        if (bytes.Contains((byte)0) || controls > bytes.Length / 100)
        {
            return null;
        }

        // Up to three bytes at the end can belong to a character that was cut off.
        for (int cut = 0; cut <= (isCut ? 3 : 0) && cut < bytes.Length; cut++)
        {
            if (System.Text.Unicode.Utf8.IsValid(bytes[..^cut]))
            {
                return Encoding.UTF8.GetString(bytes[..^cut]);
            }
        }

        return Encoding.Latin1.GetString(bytes);
    }

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        foreach (ReadOnlySpan<char> line in text.AsSpan().EnumerateLines())
        {
            // One endless line would take very long to lay out, so it is wrapped.
            ReadOnlySpan<char> rest = line;
            while (rest.Length > MaxLineLength)
            {
                lines.Add(rest[..MaxLineLength].ToString());
                rest = rest[MaxLineLength..];
            }

            lines.Add(rest.ToString());
        }

        return lines;
    }

    private static List<string> FormatBytes(ReadOnlySpan<byte> bytes)
    {
        var lines = new List<string>(bytes.Length / BytesPerLine + 1);
        var line = new StringBuilder();
        for (int start = 0; start < bytes.Length; start += BytesPerLine)
        {
            ReadOnlySpan<byte> row = bytes[start..Math.Min(start + BytesPerLine, bytes.Length)];
            line.Clear().Append($"{start:X8}  ");
            for (int i = 0; i < BytesPerLine; i++)
            {
                line.Append(i < row.Length ? $"{row[i]:X2} " : "   ").Append(i == BytesPerLine / 2 - 1 ? " " : string.Empty);
            }

            line.Append(' ');
            foreach (byte value in row)
            {
                line.Append(value is >= 32 and < 127 ? (char)value : '.');
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    private static FilePreview? LoadImage(Stream stream, string name, string size)
    {
        try
        {
            // Read the dimensions first: a tiny file can unpack to a picture that fills the memory.
            int width, height;
            using (var data = SKData.Create(stream))
            using (SKCodec? codec = data is null ? null : SKCodec.Create(data))
            {
                if (codec is null)
                {
                    return null;
                }

                (width, height) = (codec.Info.Width, codec.Info.Height);
            }

            if ((long)width * height > MaxPixels)
            {
                return new FilePreview(name, PreviewKind.Message, Tr.Get("dialogs.preview.messages.imageTooLarge", width, height));
            }

            stream.Position = 0;
            Bitmap image = width > MaxImageWidth ? Bitmap.DecodeToWidth(stream, MaxImageWidth) : new Bitmap(stream);
            return new FilePreview(name, PreviewKind.Image, Tr.Get("dialogs.preview.facts.image", width, height, size)) { Image = image, PixelSize = new PixelSize(width, height) };
        }
        catch (Exception e) when (e is not (OutOfMemoryException or IOException))
        {
            // Damaged, or not a picture after all.
            return null;
        }
    }

    private static FilePreview? LoadArchive(string path, string name, SevenZipLibrary library, CancellationToken cancellationToken)
    {
        try
        {
            using SevenZipArchive archive = library.Open(path, null, cancellationToken);
            ArchiveNode root = ArchiveNode.Build(name, archive.Entries);
            string files = Tr.Count("common.count.files", root.FileCount);
            return new FilePreview(name, PreviewKind.Archive, Tr.Get("dialogs.preview.facts.archive", archive.Format.Name, files, ArchiveNode.FormatSize(root.Size ?? 0)))
            {
                Files = [.. root.SelfAndDescendants().Where(n => !n.IsDirectory).OrderBy(n => n.FullPath, StringComparer.CurrentCultureIgnoreCase)],
            };
        }
        catch (ArchivePasswordException)
        {
            return new FilePreview(name, PreviewKind.Message, Tr.Get("dialogs.preview.messages.encryptedNames"));
        }
        catch (SevenZipException)
        {
            // Not an archive in spite of its name. It can still be shown as text or bytes.
            return null;
        }
    }
}