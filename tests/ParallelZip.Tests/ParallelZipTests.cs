using System.IO.Compression;

using PituZip.Engine;
using PituZip.Prototypes.ParallelZip;

// The writer is deprecated, but the benchmark still uses it.
#pragma warning disable CS0618

namespace ParallelZip.Tests;

public sealed class ParallelZipTests : IDisposable
{
    private const int Chunk = 10_000;

    private static readonly SevenZipLibrary Library = SevenZipLibrary.Load();
    private static readonly ParallelZipOptions Options = new() { ChunkBytes = Chunk, Threads = 4 };

    private readonly string _root = Directory.CreateTempSubdirectory("parallelzip-").FullName;

    private string Archive => Path.Combine(_root, "test.zip");

    private string Source => Path.Combine(_root, "source");

    private string Output => Path.Combine(_root, "out");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(Chunk - 1)]
    [InlineData(Chunk)]
    [InlineData(Chunk + 1)]
    [InlineData(Chunk * 7)]
    [InlineData(Chunk * 50 + 123)]
    public void FilesOfAnySizeAreTheSameInBothReaders(int size)
    {
        byte[] text = [.. Enumerable.Range(0, size).Select(i => (byte)('a' + i * i % 23))];
        var random = new byte[size];
        new Random(1).NextBytes(random);
        Add("text.txt", text);
        Add("random.bin", random);

        Create();

        using (ZipArchive archive = ZipFile.OpenRead(Archive))
        {
            Assert.Equal(text, Read(archive.GetEntry("source/text.txt")!));
            Assert.Equal(random, Read(archive.GetEntry("source/random.bin")!));
        }

        using SevenZipArchive engine = Library.Open(Archive);
        Assert.False(engine.HasErrors);
        Assert.True(engine.Test().IsSuccess);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    public void RandomDataHardlyGrows(int level)
    {
        var random = new byte[1_000_000];
        new Random(1).NextBytes(random);
        Add("random.bin", random);

        ParallelZipWriter.Create(Archive, SourceScan.Run([Source]).Items, Options with { Level = level, ChunkBytes = 200_000 });

        Assert.InRange(new FileInfo(Archive).Length, random.Length, random.Length * 1.001);
        using ZipArchive archive = ZipFile.OpenRead(Archive);
        Assert.Equal(random, Read(archive.GetEntry("source/random.bin")!));
    }

    [Fact]
    public void ExtractingInParallelRestoresTheTree()
    {
        for (int i = 0; i < 200; i++)
        {
            Add($"folder {i % 7}/ünï-{i}.txt", [.. Enumerable.Repeat((byte)i, i * 300)]);
        }

        Directory.CreateDirectory(Path.Combine(Source, "empty"));
        string first = Path.Combine(Source, "folder 1", "ünï-1.txt");
        var time = new DateTime(2020, 2, 3, 4, 5, 7, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(first, time);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(first, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Create();
        using SevenZipArchive archive = Library.Open(Archive);
        OperationSummary summary = archive.Extract(Output, new ExtractOptions { Threads = 4 });

        Assert.True(summary.IsSuccess);
        Assert.Equal(SourceScan.Run([Source]).Items.Count, summary.SucceededCount);
        foreach (string file in Directory.EnumerateFiles(Source, "*", SearchOption.AllDirectories))
        {
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(Output, "source", Path.GetRelativePath(Source, file))));
        }

        string restored = Path.Combine(Output, "source", "folder 1", "ünï-1.txt");
        Assert.True(Directory.Exists(Path.Combine(Output, "source", "empty")));
        Assert.Equal(time, File.GetLastWriteTimeUtc(restored));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(File.GetUnixFileMode(first), File.GetUnixFileMode(restored));
        }
    }

    [Fact]
    public void AFileThatChangedSinceTheScanIsAnErrorAndLeavesNothingBehind()
    {
        Add("a.bin", new byte[Chunk * 5]);
        SourceScan scan = SourceScan.Run([Source]);
        Add("a.bin", new byte[Chunk * 5 + 1]);

        Assert.Throws<IOException>(() => ParallelZipWriter.Create(Archive, scan.Items, Options));
        Assert.Equal([Source], Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void CancellingLeavesNothingBehind()
    {
        Add("a.bin", new byte[Chunk * 5]);
        SourceScan scan = SourceScan.Run([Source]);

        Assert.ThrowsAny<OperationCanceledException>(() =>
            ParallelZipWriter.Create(Archive, scan.Items, Options, new CancellationToken(canceled: true)));
        Assert.Equal([Source], Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void AnExistingFileIsNotReplaced()
    {
        Add("a.txt", [1]);
        File.WriteAllText(Archive, "mine");

        Assert.Throws<IOException>(Create);
        Assert.Equal("mine", File.ReadAllText(Archive));
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private void Add(string name, byte[] content)
    {
        string path = Path.Combine(Source, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    private void Create() => ParallelZipWriter.Create(Archive, SourceScan.Run([Source]).Items, Options);
}