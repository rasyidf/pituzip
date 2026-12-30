using System.Buffers.Binary;
using System.Security.Cryptography;

namespace SevenZip.Modules.Views;

/// <summary>The CRC-32 that zip, gzip and 7z use.</summary>
internal sealed class Crc32 : HashAlgorithm
{
    private static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(i =>
    {
        uint value = (uint)i;
        for (int bit = 0; bit < 8; bit++)
        {
            value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320 : value >> 1;
        }

        return value;
    })];

    private uint _state = uint.MaxValue;

    public Crc32() => HashSizeValue = 32;

    public override void Initialize() => _state = uint.MaxValue;

    protected override void HashCore(byte[] array, int ibStart, int cbSize) => HashCore(array.AsSpan(ibStart, cbSize));

    protected override void HashCore(ReadOnlySpan<byte> source)
    {
        uint state = _state;
        foreach (byte value in source)
        {
            state = Table[(byte)(state ^ value)] ^ (state >> 8);
        }

        _state = state;
    }

    protected override byte[] HashFinal()
    {
        var result = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(result, ~_state);
        return result;
    }
}