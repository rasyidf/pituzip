using System.Runtime.InteropServices;

namespace PituZip.Engine.Interop;

/// <summary>Item and archive property ids from PropID.h.</summary>
internal enum PropId : uint
{
    Path = 3,
    Name = 4,
    IsDir = 6,
    Size = 7,
    PackSize = 8,
    Attrib = 9,
    MTime = 12,
    Solid = 13,
    Encrypted = 15,
    Crc = 19,
    IsAnti = 21,
    Method = 22,
    Comment = 28,
    Offset = 36,
    PhySize = 44,
    PosixAttrib = 53,
    SymLink = 54,
    IsAltStream = 63,
    ErrorFlags = 71,
    EmbeddedStubSize = 88,
    HardLink = 90,
    ReadOnly = 93,
}

/// <summary>
/// Native PROPVARIANT. It is 16 bytes in 7-Zip's Unix headers but 24 in the 64-bit Windows SDK,
/// so the larger size is reserved: the engine may copy the whole struct. For the same reason, write to
/// a struct owned by the engine only through the Set methods; assigning a whole value would overrun it.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct PropVariant
{
    [FieldOffset(0)] public ushort Type;
    [FieldOffset(8)] public byte Byte;
    [FieldOffset(8)] public ushort UInt16;
    [FieldOffset(8)] public uint UInt32;
    [FieldOffset(8)] public ulong UInt64;
    [FieldOffset(8)] public nint Pointer;

    private const ushort VtEmpty = 0;
    private const ushort VtBstr = 8;
    private const ushort VtBool = 11;
    private const ushort VtUi1 = 17;
    private const ushort VtUi2 = 18;
    private const ushort VtUi4 = 19;
    private const ushort VtI8 = 20;
    private const ushort VtUi8 = 21;
    private const ushort VtFileTime = 64;

    /// <summary>True unless the value is known to be a plain number, time or nothing, which need no clearing.</summary>
    public readonly bool MayOwnMemory => Type is not (VtEmpty or VtBool or VtUi1 or VtUi2 or VtUi4 or VtI8 or VtUi8 or VtFileTime);

    /// <summary>The text, or null if this is something else.</summary>
    /// <param name="known">A string that is returned instead of a new one if it is the same text.</param>
    public readonly string? AsString(string? known = null) => Type == VtBstr ? NativeString.Read(Pointer, known) : null;

    public readonly byte[]? AsBytes() => Type == VtBstr ? NativeString.ReadBytes(Pointer) : null;

    public readonly bool? AsBool() => Type == VtBool ? UInt16 != 0 : null;

    public readonly ulong? AsUInt64() => Type switch
    {
        VtUi1 => Byte,
        VtUi2 => UInt16,
        VtUi4 => UInt32,
        VtUi8 or VtI8 => UInt64,
        _ => null,
    };

    public readonly DateTime? AsDateTimeUtc() =>
        Type == VtFileTime && UInt64 is > 0 and <= MaxFileTime ? DateTime.FromFileTimeUtc((long)UInt64) : null;

    /// <summary>Size of the engine's own PROPVARIANT, for building native arrays.</summary>
    public static readonly int NativeSize = OperatingSystem.IsWindows() && nint.Size == 8 ? 24 : 16;

    public static unsafe void Set(PropVariant* target, bool value)
    {
        target->Type = VtBool;
        target->UInt16 = value ? ushort.MaxValue : (ushort)0;
    }

    public static unsafe void Set(PropVariant* target, uint value)
    {
        target->Type = VtUi4;
        target->UInt32 = value;
    }

    public static unsafe void Set(PropVariant* target, ulong value)
    {
        target->Type = VtUi8;
        target->UInt64 = value;
    }

    public static unsafe void Set(PropVariant* target, DateTime utc)
    {
        target->Type = VtFileTime;
        target->UInt64 = (ulong)utc.ToFileTimeUtc();
    }

    /// <summary>Stores a string allocated with <see cref="SevenZipLibrary.AllocateString"/>; the receiver frees it.</summary>
    public static unsafe void SetString(PropVariant* target, nint bstr)
    {
        target->Type = VtBstr;
        target->Pointer = bstr;
    }

    // DateTime.MaxValue as a FILETIME.
    private const ulong MaxFileTime = 2650467743999999999;
}