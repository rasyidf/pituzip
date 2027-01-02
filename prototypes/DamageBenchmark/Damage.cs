namespace PituZip.Prototypes.DamageBenchmark;

/// <summary>One way to damage an archive.</summary>
/// <param name="Name">Name for the tables.</param>
/// <param name="Repeats">How often it is done, each time at other places. One if it always gives the same.</param>
/// <param name="Apply">Changes the bytes of an archive in one file, and returns the damaged ones.</param>
internal sealed record Damage(string Name, int Repeats, Func<byte[], Random, byte[]> Apply)
{
    private const int EdgeSize = 1024;

    /// <summary>No damage. Shows that the measurement itself is right.</summary>
    public static Damage None { get; } = new("None", 1, (bytes, _) => bytes);

    /// <summary>All damage to an archive in one file.</summary>
    /// <param name="repeats">How often to repeat random damage.</param>
    public static IReadOnlyList<Damage> All(int repeats) =>
    [
        None,
        CutEnd(1),
        CutEnd(5),
        CutEnd(20),
        ChangeBits(1, repeats),
        ChangeBits(16, repeats),
        ChangeBits(256, repeats),
        new("First 1 KB overwritten", 1, (bytes, random) => Overwrite(bytes, 0, random)),
        new("Last 1 KB overwritten", 1, (bytes, random) => Overwrite(bytes, Math.Max(0, bytes.Length - EdgeSize), random)),
    ];

    private static Damage CutEnd(int percent) => new($"Last {percent}% missing", 1, (bytes, _) => bytes[..(int)(bytes.Length * (100L - percent) / 100)]);

    private static Damage ChangeBits(int count, int repeats) => new($"{count} changed bit{(count == 1 ? "" : "s")}", repeats, (bytes, random) =>
    {
        byte[] changed = [.. bytes];
        for (int i = 0; i < count; i++)
        {
            changed[random.Next(changed.Length)] ^= (byte)(1 << random.Next(8));
        }

        return changed;
    });

    private static byte[] Overwrite(byte[] bytes, int start, Random random)
    {
        byte[] changed = [.. bytes];
        random.NextBytes(changed.AsSpan(start, Math.Min(EdgeSize, changed.Length - start)));
        return changed;
    }
}