using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace PituZip.Engine;

/// <summary>
/// The mark that a file came from the internet: quarantine on macOS, the zone identifier on Windows. The system checks
/// marked programs before they run, so what comes out of a marked archive has to be marked too. Linux has no such mark.
/// </summary>
public static partial class DownloadMark
{
    private const string QuarantineName = "com.apple.quarantine";
    private const string ZoneStream = ":Zone.Identifier";
    private const int MaxLength = 4096;

    /// <summary>Marks a file like another one. Does nothing if that one has no mark.</summary>
    /// <param name="source">The file that may have the mark.</param>
    /// <param name="target">An existing file, which has to be writable.</param>
    public static void Copy(string source, string target) => Write(target, Read(source));

    /// <summary>Marks a file as coming from the internet. Replaces a mark it has.</summary>
    /// <param name="path">An existing file, which has to be writable.</param>
    public static void Add(string path) => Write(path, New());

    /// <summary>
    /// Makes the mark for something that comes from the internet now, or returns null if the system has none. It does not say
    /// from where, because the address can be private.
    /// </summary>
    internal static string? New()
    {
        // The flags that browsers set, the time, and the program. The system asks before it opens such a file.
        return OperatingSystem.IsMacOS() ? string.Create(CultureInfo.InvariantCulture, $"0081;{DateTimeOffset.UtcNow.ToUnixTimeSeconds():x8};PituZip;")
            : OperatingSystem.IsWindows() ? ZoneOnly("ZoneId=3") : null;
    }

    /// <summary>Reads the mark for files that come out of this one, or returns null if it has none.</summary>
    internal static string? Read(string path)
    {
        if (OperatingSystem.IsMacOS())
        {
            var buffer = new byte[MaxLength];
            nint length = GetAttribute(path, QuarantineName, buffer, buffer.Length, 0, 0);
            return length > 0 ? WithoutApproval(Encoding.UTF8.GetString(buffer, 0, (int)length)) : null;
        }

        return OperatingSystem.IsWindows() ? ReadZone(path) : null;
    }

    /// <summary>
    /// Sets the mark. Fails silently, because some disks cannot store it, such as those with FAT on Windows.
    /// </summary>
    internal static void Write(string path, string? mark)
    {
        if (mark is null)
        {
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            byte[] value = Encoding.UTF8.GetBytes(mark);
            _ = SetAttribute(path, QuarantineName, value, value.Length, 0, 0);
        }
        else if (OperatingSystem.IsWindows())
        {
            try
            {
                File.WriteAllText(path + ZoneStream, mark);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
            }
        }
    }

    /// <summary>Creates a folder and those above it. New ones get the mark on macOS, where an app is a folder.</summary>
    internal static void CreateDirectory(string path, string? mark)
    {
        var created = new Stack<string>();
        if (mark is not null && OperatingSystem.IsMacOS())
        {
            for (string? folder = path; folder is not null && !Path.Exists(folder); folder = Path.GetDirectoryName(folder))
            {
                created.Push(folder);
            }
        }

        Directory.CreateDirectory(path);
        foreach (string folder in created)
        {
            Write(folder, mark);
        }
    }

    /// <summary>Clears the flag that says the user allowed the file to open: that was about the archive, not its content.</summary>
    internal static string WithoutApproval(string quarantine)
    {
        const int approved = 0x40;
        string[] fields = quarantine.Split(';');
        if (int.TryParse(fields[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int flags))
        {
            fields[0] = (flags & ~approved).ToString("x4", CultureInfo.InvariantCulture);
        }

        return string.Join(';', fields);
    }

    /// <summary>Keeps only the zone. The rest says where the file came from, which should not travel on with its content.</summary>
    internal static string? ZoneOnly(string text)
    {
        string? line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("ZoneId=", StringComparison.OrdinalIgnoreCase));
        return line is null ? null : $"[ZoneTransfer]\r\n{line}\r\n";
    }

    private static string? ReadZone(string path)
    {
        try
        {
            using var reader = new StreamReader(path + ZoneStream);
            var buffer = new char[MaxLength];
            return ZoneOnly(new string(buffer, 0, reader.ReadBlock(buffer)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    [LibraryImport("libSystem.dylib", EntryPoint = "getxattr", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetAttribute(string path, string name, [Out] byte[] value, nint size, uint position, int options);

    [LibraryImport("libSystem.dylib", EntryPoint = "setxattr", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SetAttribute(string path, string name, byte[] value, nint size, uint position, int options);
}