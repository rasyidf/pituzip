using System.Runtime.InteropServices;
using System.Text;

namespace PituZip.Engine.Interop;

/// <summary>
/// Reads the engine's BSTR values. The engine uses the platform wchar_t: UTF-16 on Windows and
/// 4-byte units elsewhere, so the marshaller's built-in (UTF-16) BSTR support is not usable.
/// </summary>
internal static unsafe class NativeString
{
    public static readonly int CharSize = OperatingSystem.IsWindows() ? 2 : 4;

    /// <summary>Copies the payload of a BSTR, using the byte length stored just before it.</summary>
    public static byte[] ReadBytes(nint bstr) =>
        bstr == 0 ? [] : new ReadOnlySpan<byte>((void*)bstr, checked((int)*((uint*)bstr - 1))).ToArray();

    /// <summary>Reads a BSTR.</summary>
    /// <param name="bstr">The string, or 0 for an empty one.</param>
    /// <param name="known">A string that is returned instead of a new one if it is the same text.</param>
    public static string Read(nint bstr, string? known = null)
    {
        if (bstr == 0)
        {
            return string.Empty;
        }

        int byteLength = checked((int)*((uint*)bstr - 1));
        if (CharSize == 2)
        {
            var text = new ReadOnlySpan<char>((void*)bstr, byteLength / 2);
            return known is not null && text.SequenceEqual(known) ? known : new string(text);
        }

        var units = new ReadOnlySpan<uint>((void*)bstr, byteLength / 4);
        return known is not null && IsSame(units, known) ? known : DecodeWide(units);
    }

    /// <summary>Reads a zero-terminated wchar_t string.</summary>
    public static string ReadTerminated(nint text)
    {
        if (CharSize == 2)
        {
            return new string((char*)text);
        }

        int length = 0;
        while (((uint*)text)[length] != 0)
        {
            length++;
        }

        return DecodeWide(new ReadOnlySpan<uint>((void*)text, length));
    }

    // Some handlers leave UTF-16 surrogate halves in separate 4-byte units, which a strict
    // UTF-32 decoder would replace. Passing units up to 0xFFFF through as-is rejoins the pairs.
    internal static string DecodeWide(ReadOnlySpan<uint> units)
    {
        if (!units.ContainsAnyExceptInRange(0u, 0xFFFFu))
        {
            return string.Create(units.Length, units, static (chars, source) =>
            {
                for (int i = 0; i < chars.Length; i++)
                {
                    chars[i] = (char)source[i];
                }
            });
        }

        var result = new StringBuilder(units.Length);
        foreach (uint unit in units)
        {
            if (unit <= 0xFFFF)
            {
                result.Append((char)unit);
            }
            else
            {
                result.Append(unit <= 0x10FFFF ? char.ConvertFromUtf32((int)unit) : "\uFFFD");
            }
        }

        return result.ToString();
    }

    private static bool IsSame(ReadOnlySpan<uint> units, string text)
    {
        if (units.Length != text.Length)
        {
            return false;
        }

        for (int i = 0; i < units.Length; i++)
        {
            if (units[i] != text[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Allocates a BSTR that the engine will free.</summary>
    public static nint Allocate(string value, delegate* unmanaged<byte*, uint, nint> sysAllocStringLen)
    {
        if (OperatingSystem.IsWindows())
        {
            return Marshal.StringToBSTR(value);
        }

        // One UTF-16 unit per 4-byte slot, as the engine does itself: its 7z writer and key derivation
        // keep only the low 16 bits, so real UTF-32 would corrupt characters such as emoji.
        var units = new uint[value.Length + 1];
        for (int i = 0; i < value.Length; i++)
        {
            units[i] = value[i];
        }

        fixed (uint* data = units)
        {
            return sysAllocStringLen((byte*)data, (uint)value.Length);
        }
    }
}