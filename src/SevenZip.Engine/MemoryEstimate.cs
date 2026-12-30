namespace SevenZip.Engine;

/// <summary>Approximate memory needs, by the formulas 7-Zip shows in its own dialog.</summary>
/// <param name="Compress">Bytes needed to create the archive.</param>
/// <param name="Extract">Bytes needed to extract it.</param>
public sealed record MemoryEstimate(long Compress, long Extract)
{
    private const long Megabyte = 1 << 20;

    /// <summary>Estimates the need of LZMA and LZMA2. Returns null for methods that never need much.</summary>
    /// <param name="format">The format to write.</param>
    /// <param name="settings">The settings; threads default to all processors.</param>
    public static MemoryEstimate? For(FormatProfile format, CompressionSettings settings)
    {
        if (settings.Strength == CompressionStrength.Store || !format.UsesDictionary(settings.Method))
        {
            return null;
        }

        long dictionary = settings.DictionaryMegabytes * Megabyte ?? DefaultDictionary(settings.Strength);
        bool strong = settings.Strength >= CompressionStrength.Normal;
        int threads = settings.Threads ?? Environment.ProcessorCount;

        // Hash table, match finder tables and window of one encoder.
        long hash = Math.Max(1L << 16, (long)System.Numerics.BitOperations.RoundUpToPowerOf2((ulong)dictionary) / 2);
        hash = hash > 1 << 24 ? hash / 2 : hash;
        long encoder = hash * 4 + dictionary * (strong ? 8 : 4) + 2 * Megabyte;
        int threadsPerEncoder = strong && threads > 1 ? 2 : 1;
        if (threadsPerEncoder == 2)
        {
            encoder += 6 * Megabyte;
        }

        int encoders = settings.Method == CompressionMethod.Lzma ? 1 : Math.Max(1, threads / threadsPerEncoder);
        long block = encoders == 1
            ? dictionary + dictionary / 2
            : Math.Max(dictionary, Math.Clamp(dictionary * 4, Megabyte, 256 * Megabyte));
        return new MemoryEstimate(encoders * (encoder + block), dictionary + 2 * Megabyte);
    }

    // LzmaEncProps_Normalize in LzmaEnc.c, for 64-bit systems.
    private static long DefaultDictionary(CompressionStrength strength) => strength switch
    {
        CompressionStrength.Fastest => 256 * 1024,
        CompressionStrength.Fast => 4 * Megabyte,
        CompressionStrength.Normal => 32 * Megabyte,
        CompressionStrength.Maximum => 128 * Megabyte,
        _ => 256 * Megabyte,
    };
}