using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PituZip.Modules.Views;

/// <summary>The CRC-32 that zip, gzip and 7z use.</summary>
internal sealed class Crc32 : HashAlgorithm
{
    private readonly System.IO.Hashing.Crc32 _crc = new();

    public Crc32() => HashSizeValue = 32;

    public override void Initialize() => _crc.Reset();

    protected override void HashCore(byte[] array, int ibStart, int cbSize) => HashCore(array.AsSpan(ibStart, cbSize));

    protected override void HashCore(ReadOnlySpan<byte> source) => _crc.Append(source);

    protected override byte[] HashFinal()
    {
        // Checksums are written with the highest byte first. The library returns the lowest first.
        var result = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(result, _crc.GetCurrentHashAsUInt32());
        return result;
    }
}