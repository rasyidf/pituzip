using System.Text;

namespace PituZip.Prototypes.DamageBenchmark;

/// <summary>The files that go into every archive: small and large, text and data that cannot be compressed. They are the same in every run.</summary>
internal sealed class TestFiles
{
    private const int Count = 150;
    private const int BlockSize = 4096;

    private static readonly string[] Words = ["archive", "the", "folder", "of", "a", "file", "picture", "and", "letter", "in", "summer", "report", "with", "number"];

    /// <summary>Writes the files.</summary>
    /// <param name="folder">An empty folder.</param>
    public TestFiles(string folder)
    {
        Folder = folder;
        var random = new Random(20270102);
        for (int i = 0; i < Count; i++)
        {
            int size = i == 75 ? 0 : (i % 30) switch
            {
                7 => 1_500_000 + random.Next(500_000),
                var n when n % 3 == 0 => 50_000 + random.Next(150_000),
                _ => 200 + random.Next(20_000),
            };
            bool isText = i % 2 == 0;
            byte[] bytes = isText ? MakeText(random, size) : new byte[size];
            if (!isText)
            {
                random.NextBytes(bytes);
            }

            string name = $"d{i / 25:00}/f{i:000}.{(isText ? "txt" : "bin")}";
            string path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
            File.SetLastWriteTimeUtc(path, new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc));
            Content[name] = bytes;
        }

        foreach (string sub in Directory.GetDirectories(folder))
        {
            Directory.SetLastWriteTimeUtc(sub, new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        }
    }

    /// <summary>Where they are.</summary>
    public string Folder { get; }

    /// <summary>What is in each file, by its path in the archive.</summary>
    public Dictionary<string, byte[]> Content { get; } = [];

    /// <summary>Size of all files.</summary>
    public long TotalBytes => Content.Values.Sum(c => (long)c.Length);

    /// <summary>Counts the bytes that are right and in their place, in blocks of 4 KB so that chance does not count.</summary>
    public static long CountRight(byte[] original, byte[] actual)
    {
        long right = 0;
        for (int start = 0; start < original.Length && start < actual.Length; start += BlockSize)
        {
            int length = Math.Min(BlockSize, original.Length - start);
            if (start + length <= actual.Length && original.AsSpan(start, length).SequenceEqual(actual.AsSpan(start, length)))
            {
                right += length;
            }
        }

        return right;
    }

    private static byte[] MakeText(Random random, int size)
    {
        var text = new StringBuilder(size + 16);
        while (text.Length < size)
        {
            text.Append(Words[random.Next(Words.Length)]).Append(random.Next(12) == 0 ? '\n' : ' ');
        }

        return Encoding.ASCII.GetBytes(text.ToString(0, size));
    }
}