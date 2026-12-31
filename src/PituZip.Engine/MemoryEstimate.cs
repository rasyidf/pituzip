using System.Globalization;

namespace PituZip.Engine;

/// <summary>Approximate memory needs, by the formulas 7-Zip shows in its own dialog.</summary>
/// <param name="Compress">Bytes needed to create the archive.</param>
/// <param name="Extract">Bytes needed to extract it.</param>
public sealed record MemoryEstimate(long Compress, long Extract)
{
    /// <summary>How much memory extracting may take before the user has to agree: 4 GB, or half of what the computer has.</summary>
    public static long DefaultLimit => Math.Min(4L << 30, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2);

    private const long Megabyte = 1 << 20;

    // Keeps the sums in range, whatever sizes a damaged archive claims.
    private const long MaxSize = 1L << 50;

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
        long block = format.BlockMegabytes(settings) is { } chosen ? chosen * Megabyte
            : encoders == 1
            ? dictionary + dictionary / 2
            : Math.Max(dictionary, Math.Clamp(dictionary * 4, Megabyte, 256 * Megabyte));
        return new MemoryEstimate(encoders * (encoder + block), dictionary + 2 * Megabyte);
    }

    /// <summary>
    /// Estimates the bytes needed to extract or test items, from the methods the engine names: the archive chooses the size of
    /// the dictionary, and it can be many gigabytes.
    /// </summary>
    /// <param name="entries">The items.</param>
    /// <returns>
    /// The need of the most demanding item, or 0 if none is known to need much. The engine does not tell the size for Zstandard,
    /// and for LZMA in zip files.
    /// </returns>
    public static long ToExtract(IEnumerable<ArchiveEntry> entries)
    {
        long most = 0;
        string? last = null;
        foreach (ArchiveEntry entry in entries)
        {
            // Most items have the same method as the one before.
            if (entry.Method != last)
            {
                last = entry.Method;
                most = Math.Max(most, OfMethod(last));
            }
        }

        return most == 0 ? 0 : most + 2 * Megabyte;
    }

    /// <summary>Adds up the dictionaries in a text such as "BCJ2 LZMA:26 LZMA:20", "PPMD:o8:mem512m" or "v7:m5:64G".</summary>
    internal static long OfMethod(ReadOnlySpan<char> method)
    {
        long sum = 0;
        foreach (Range coder in method.Split(' '))
        {
            ReadOnlySpan<char> name = [];
            foreach (Range range in method[coder].Split(':'))
            {
                ReadOnlySpan<char> part = method[coder][range];
                long size = name switch
                {
                    "LZMA" or "LZMA2" => ReadSize(part),
                    _ when name.Equals("PPMD", StringComparison.OrdinalIgnoreCase) => part.StartsWith("mem") ? ReadSize(part[3..]) : 0,

                    // The methods of rar. The first one only stores.
                    ['m', >= '1' and <= '5'] => ReadSize(part),
                    _ => 0,
                };
                sum = Math.Min(MaxSize, sum + size);

                // The size of PPMd comes after another setting. For the others it is right after the name.
                name = name.Equals("PPMD", StringComparison.OrdinalIgnoreCase) ? name : part;
            }
        }

        return sum;
    }

    /// <summary>Reads a size with a unit, such as "1536m" or "64G". A number alone is a power of two.</summary>
    private static long ReadSize(ReadOnlySpan<char> text)
    {
        int shift = text is [.., var unit] ? char.ToLowerInvariant(unit) switch { 'b' => 0, 'k' => 10, 'm' => 20, 'g' => 30, _ => -1 } : -1;
        if (!long.TryParse(shift < 0 ? text : text[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out long number))
        {
            return 0;
        }

        return shift < 0 ? number < 50 ? 1L << (int)number : MaxSize
            : number > MaxSize >> shift ? MaxSize : number << shift;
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