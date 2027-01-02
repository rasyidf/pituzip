using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using PituZip.Engine.Interop;

namespace PituZip.Engine;

/// <summary>What is known about the signature of a program.</summary>
public enum SignatureState
{
    /// <summary>There is none.</summary>
    None,

    /// <summary>There is one, but this system cannot check it.</summary>
    Unchecked,

    /// <summary>It fits the whole file, and Windows trusts who made it.</summary>
    Valid,

    /// <summary>It fits the whole file, but Windows does not trust who made it.</summary>
    Untrusted,

    /// <summary>It does not fit: the file was changed or damaged.</summary>
    Broken,
}

/// <summary>
/// What is known about the program in a self-extracting file. None of it says that the program is safe, as an original
/// program can have anything behind it.
/// </summary>
public sealed record ProgramFacts
{
    private const int MaxInstructions = 64 * 1024;
    private const int MaxHeader = 64 * 1024;
    private const int SectionSize = 40;

    // SHA-256 of programs from official installers, with their length. Add more only with the source beside them.
    private static readonly (string Name, int Length, string Hash)[] Known =
    [
        // 7z.sfx from https://github.com/ip7z/7zip/releases/download/26.06/7z2606-x64.exe, as in scripts/fetch-sfx.sh
        ("7-Zip 26.06", 214016, "73af2700392aa92bc9342ae63844dfeed157d8d68bd356326a9bddb5e9e312d7"),
    ];

    /// <summary>The release whose program is the same in every byte, such as "7-Zip 26.06", or null if it is not known.</summary>
    public string? KnownAs { get; private init; }

    /// <summary>Text between program and archive that tells the program what to do, or null. It can start a file after extracting.</summary>
    public string? Instructions { get; private init; }

    /// <summary>True if there is something else between program and archive.</summary>
    public bool HasOtherData { get; private init; }

    /// <summary>What is known about the signature.</summary>
    public SignatureState Signature { get; private init; }

    /// <summary>Who signed it, if Windows says so.</summary>
    public string? Signer { get; private init; }

    /// <summary>Reads what is before the archive.</summary>
    /// <param name="stream">The whole file.</param>
    /// <param name="archiveStart">Where the archive starts.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    internal static ProgramFacts Read(Stream stream, long archiveStart, CancellationToken cancellationToken)
    {
        Layout? layout = ReadLayout(stream);
        string? knownAs = null;
        long end = Math.Min(layout?.End ?? archiveStart, archiveStart);
        foreach ((string name, int length, string hash) in Known)
        {
            if (length <= archiveStart && Hash(stream, length, cancellationToken) == hash)
            {
                knownAs = name;
                end = length;
                break;
            }
        }

        // A signature that was there before the archive belongs to the program.
        (long signatureStart, long signatureLength) = layout is null ? default : (layout.SignatureStart, layout.SignatureLength);
        if (signatureLength > 0 && signatureStart >= end && signatureStart + signatureLength <= archiveStart)
        {
            end = signatureStart + signatureLength;
        }

        (string? instructions, bool hasOtherData) = ReadBetween(stream, end, archiveStart);
        return new ProgramFacts
        {
            KnownAs = knownAs,
            Instructions = instructions,
            HasOtherData = hasOtherData,
            Signature = signatureLength > 0 ? SignatureState.Unchecked : SignatureState.None,
        };
    }

    /// <summary>Where the program itself ends, or 0 if this is none.</summary>
    internal static long FindEnd(Stream stream) => ReadLayout(stream)?.End ?? 0;

    /// <summary>Lets Windows check the signature. Returns the same facts on other systems.</summary>
    internal ProgramFacts CheckSignature(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return this;
        }

        (SignatureState state, string? signer) = WindowsSignature.Check(path);
        return this with { Signature = state, Signer = signer };
    }

    private static string Hash(Stream stream, int length, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        stream.Position = 0;
        while (length > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = stream.Read(buffer, 0, Math.Min(buffer.Length, length));
            if (read == 0)
            {
                break;
            }

            hash.AppendData(buffer, 0, read);
            length -= read;
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static (string? Instructions, bool HasOtherData) ReadBetween(Stream stream, long start, long end)
    {
        if (end <= start)
        {
            return (null, false);
        }

        var data = new byte[Math.Min(end - start, MaxInstructions)];
        stream.Position = start;
        int length = stream.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);
        Span<byte> between = data.AsSpan(0, length).Trim((byte)0);
        if (between.IsEmpty)
        {
            // Programs are often filled up with zeros.
            return (null, end - start > MaxInstructions);
        }

        // The programs from 7-Zip for installers read a block of text that starts like this.
        int text = between.IndexOf(";!@Install@!"u8);
        return text < 0 ? (null, true) : (Encoding.UTF8.GetString(between[text..]), text > 0 || end - start > MaxInstructions);
    }

    /// <summary>Reads where the parts of a Windows program are. Returns null if the file is none.</summary>
    private static Layout? ReadLayout(Stream stream)
    {
        var header = new byte[MaxHeader];
        stream.Position = 0;
        int length = stream.ReadAtLeast(header, (int)Math.Min(header.Length, stream.Length), throwOnEndOfStream: false);
        ReadOnlySpan<byte> data = header.AsSpan(0, length);
        if (length < 64 || !data.StartsWith("MZ"u8))
        {
            return null;
        }

        uint at = BinaryPrimitives.ReadUInt32LittleEndian(data[60..]);
        if (at > length - 26 || !data[(int)at..].StartsWith("PE\0\0"u8))
        {
            return null;
        }

        ReadOnlySpan<byte> program = data[(int)at..];
        int sections = BinaryPrimitives.ReadUInt16LittleEndian(program[6..]);
        int optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(program[20..]);
        int table = 24 + optionalSize;
        if (program.Length < table + (sections * SectionSize))
        {
            return null;
        }

        long end = at + table + (sections * SectionSize);
        for (int i = 0; i < sections; i++)
        {
            ReadOnlySpan<byte> section = program[(table + (i * SectionSize))..];
            long size = BinaryPrimitives.ReadUInt32LittleEndian(section[16..]);
            end = size == 0 ? end : Math.Max(end, size + BinaryPrimitives.ReadUInt32LittleEndian(section[20..]));
        }

        // The fifth entry of the data directories. Unlike the others, it has a place in the file and not in memory.
        int directories = BinaryPrimitives.ReadUInt16LittleEndian(program[24..]) == 0x20B ? 112 : 96;
        int entry = directories + (4 * 8);
        return optionalSize < entry + 8 ? new Layout(end, 0, 0) : new Layout(end,
            BinaryPrimitives.ReadUInt32LittleEndian(program[(24 + entry)..]), BinaryPrimitives.ReadUInt32LittleEndian(program[(24 + entry + 4)..]));
    }

    private sealed record Layout(long End, long SignatureStart, long SignatureLength);
}