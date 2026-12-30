using System.Buffers.Binary;
using System.Text;

using SevenZip.Engine;

namespace PituZip.Prototypes.ParallelZip;

/// <summary>One item of the zip file being written, and its headers.</summary>
internal sealed class ZipItem
{
    private const uint Max32 = uint.MaxValue;
    private const ushort Zip64Version = 45;
    private const ushort DeflateVersion = 20;
    private const int UnixTypeFolder = 0x4000;
    private const int UnixTypeFile = 0x8000;

    private readonly byte[] _name;
    private readonly bool _isUtf8;
    private readonly bool _reservesZip64;
    private readonly DateTime _modifiedUtc;
    private readonly uint _attributes;
    private readonly bool _isUnix;

    public ZipItem(SourceItem source, long offset)
    {
        string path = source.IsDirectory ? source.ArchivePath + "/" : source.ArchivePath;
        _name = Encoding.UTF8.GetBytes(path);
        if (_name.Length > ushort.MaxValue)
        {
            throw new InvalidDataException($"The path is too long for zip: {path}");
        }

        _isUtf8 = _name.Length != path.Length;
        _modifiedUtc = source.ModifiedUtc;
        _isUnix = source.UnixMode is not null;
        _attributes = (source.IsDirectory ? 0x10u : 0u)
            | (source.UnixMode is { } mode ? (uint)((source.IsDirectory ? UnixTypeFolder : UnixTypeFile) | (int)mode) << 16 : 0);
        Offset = offset;

        // The header has to have its final length before the packed size is known. Deflate can make data slightly larger.
        _reservesZip64 = source.Size >= 0xF000_0000;
    }

    public long Offset { get; }

    public bool IsStored { get; set; } = true;

    public uint Crc { get; set; }

    public long Size { get; set; }

    public long PackedSize { get; set; }

    public void WriteLocalHeader(Stream stream)
    {
        var extra = new List<byte>();
        if (_reservesZip64)
        {
            Add16(extra, 1);
            Add16(extra, 16);
            Add64(extra, Size);
            Add64(extra, PackedSize);
        }
        else if (Size >= Max32 || PackedSize >= Max32)
        {
            throw new InvalidDataException("The file grew past 4 GB while it was read.");
        }

        AddTime(extra);
        var header = new List<byte>(30 + _name.Length + extra.Count);
        Add32(header, 0x04034B50);
        AddCommon(header, _reservesZip64, _reservesZip64, _reservesZip64, extra.Count);
        header.AddRange(_name);
        header.AddRange(extra);
        stream.Write([.. header]);
    }

    public void WriteCentralHeader(Stream stream)
    {
        // Only the fields that do not fit are in the zip64 record.
        bool largeSize = Size >= Max32;
        bool largePacked = PackedSize >= Max32;
        bool largeOffset = Offset >= Max32;
        var large = new List<byte>();
        if (largeSize)
        {
            Add64(large, Size);
        }

        if (largePacked)
        {
            Add64(large, PackedSize);
        }

        if (largeOffset)
        {
            Add64(large, Offset);
        }

        var extra = new List<byte>();
        if (large.Count > 0)
        {
            Add16(extra, 1);
            Add16(extra, (ushort)large.Count);
            extra.AddRange(large);
        }

        AddTime(extra);
        var header = new List<byte>(46 + _name.Length + extra.Count);
        Add32(header, 0x02014B50);
        Add16(header, (ushort)((_isUnix ? 3 << 8 : 0) | Zip64Version));
        AddCommon(header, large.Count > 0 || _reservesZip64, largeSize, largePacked, extra.Count);
        Add16(header, 0); // comment length
        Add16(header, 0); // disk number
        Add16(header, 0); // internal attributes
        Add32(header, _attributes);
        Add32(header, largeOffset ? Max32 : (uint)Offset);
        header.AddRange(_name);
        header.AddRange(extra);
        stream.Write([.. header]);
    }

    /// <summary>Writes what comes after all central headers.</summary>
    public static void WriteEnd(Stream stream, long count, long start)
    {
        long end = stream.Position;
        long size = end - start;
        var bytes = new List<byte>();
        if (count >= ushort.MaxValue || size >= Max32 || start >= Max32)
        {
            Add32(bytes, 0x06064B50);
            Add64(bytes, 44);
            Add16(bytes, Zip64Version);
            Add16(bytes, Zip64Version);
            Add32(bytes, 0);
            Add32(bytes, 0);
            Add64(bytes, count);
            Add64(bytes, count);
            Add64(bytes, size);
            Add64(bytes, start);

            Add32(bytes, 0x07064B50);
            Add32(bytes, 0);
            Add64(bytes, end);
            Add32(bytes, 1);
        }

        ushort shortCount = (ushort)Math.Min(count, ushort.MaxValue);
        Add32(bytes, 0x06054B50);
        Add16(bytes, 0);
        Add16(bytes, 0);
        Add16(bytes, shortCount);
        Add16(bytes, shortCount);
        Add32(bytes, (uint)Math.Min(size, Max32));
        Add32(bytes, (uint)Math.Min(start, Max32));
        Add16(bytes, 0);
        stream.Write([.. bytes]);
    }

    /// <summary>Adds the fields that both headers have, from the needed version to the length of the extra field.</summary>
    private void AddCommon(List<byte> header, bool zip64, bool largeSize, bool largePacked, int extraLength)
    {
        Add16(header, zip64 ? Zip64Version : DeflateVersion);
        Add16(header, (ushort)(_isUtf8 ? 1 << 11 : 0));
        Add16(header, (ushort)(IsStored ? 0 : 8));
        Add32(header, ToDosTime(_modifiedUtc.ToLocalTime()));
        Add32(header, Crc);
        Add32(header, largePacked ? Max32 : (uint)PackedSize);
        Add32(header, largeSize ? Max32 : (uint)Size);
        Add16(header, (ushort)_name.Length);
        Add16(header, (ushort)extraLength);
    }

    /// <summary>Adds the time in UTC. The normal field is local time in steps of two seconds.</summary>
    private void AddTime(List<byte> extra)
    {
        long seconds = new DateTimeOffset(_modifiedUtc).ToUnixTimeSeconds();
        if (seconds is >= 0 and <= int.MaxValue)
        {
            Add16(extra, 0x5455);
            Add16(extra, 5);
            extra.Add(1);
            Add32(extra, (uint)seconds);
        }
    }

    private static uint ToDosTime(DateTime time) => time.Year switch
    {
        < 1980 => 1 << 21 | 1 << 16,
        > 2107 => 0xFF9F_BF7D,
        _ => (uint)((time.Year - 1980) << 25 | time.Month << 21 | time.Day << 16 | time.Hour << 11 | time.Minute << 5 | time.Second / 2),
    };

    private static void Add16(List<byte> target, ushort value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        target.AddRange(bytes);
    }

    private static void Add32(List<byte> target, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        target.AddRange(bytes);
    }

    private static void Add64(List<byte> target, long value)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        target.AddRange(bytes);
    }
}