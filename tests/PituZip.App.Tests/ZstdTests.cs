using System.Security.Cryptography;

using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>Files that the app compresses with Zstandard. The 7-Zip engine, which opens them, is another implementation.</summary>
public class ZstdTests : AppTestBase
{
    private IOutputFormat Format => ViewModel.Extensions.Formats.Single(f => f.Id == "zst");

    private string WriteSource(int length)
    {
        // Half of it compresses.
        byte[] content = new byte[length];
        RandomNumberGenerator.Fill(content.AsSpan(0, length / 2));
        string path = Path.Combine(Root, "data.bin");
        File.WriteAllBytes(path, content);
        return path;
    }

    private OutputJob Job(string source, CompressionSettings settings, bool overwrite = false, IProgress<OperationProgress>? progress = null,
        CancellationToken? token = null) =>
        new(Library.Value, source + ".zst", SourceScan.Run([source], cancellationToken: TestContext.Current.CancellationToken).Items, settings, overwrite, progress, token ?? TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(CompressionStrength.Fastest, 1, 3_000_000)]
    [InlineData(CompressionStrength.Fast, 2, 3_000_000)]
    [InlineData(CompressionStrength.Normal, null, 3_000_000)]
    [InlineData(CompressionStrength.Maximum, 4, 3_000_000)]
    [InlineData(CompressionStrength.Ultra, 2, 3_000_000)]
    [InlineData(CompressionStrength.Normal, null, 0)]
    public void The_engine_reads_every_strength(CompressionStrength strength, int? threads, int length)
    {
        string source = WriteSource(length);
        CompressionSettings settings = new() { Strength = strength, Threads = threads };
        Assert.True(Format.Create(Job(source, settings)).IsSuccess);

        using SevenZipArchive archive = Library.Value.Open(source + ".zst", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("data.bin", Assert.Single(archive.Entries).Path);
        Assert.True(archive.Extract(Output, new ExtractOptions(), cancellationToken: TestContext.Current.CancellationToken).IsSuccess);
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(Path.Combine(Output, "data.bin")));
        Assert.True(length == 0 || new FileInfo(source + ".zst").Length < length * 0.55);
    }

    [Fact]
    public void Stopping_or_failing_leaves_nothing_behind()
    {
        string source = WriteSource(5_000_000);
        using var stop = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => Format.Create(Job(source, new(), progress: new Stop(stop), token: stop.Token)));
        Assert.Equal([source], Directory.GetFiles(Root, "*data*").Concat(Directory.GetFiles(Root, ".*7zpart*")));

        File.WriteAllText(source + ".zst", "old");
        Assert.Throws<IOException>(() => Format.Create(Job(source, new())));
        Assert.Equal("old", File.ReadAllText(source + ".zst"));
        Assert.True(Format.Create(Job(source, new(), overwrite: true)).IsSuccess);
    }

    [Fact]
    public void More_threads_and_strength_need_more_memory()
    {
        long Need(CompressionStrength strength, int threads) => Format.EstimateMemory(new() { Strength = strength, Threads = threads })!.Compress;
        Assert.True(Need(CompressionStrength.Ultra, 8) > Need(CompressionStrength.Normal, 8));
        Assert.True(Need(CompressionStrength.Normal, 8) > Need(CompressionStrength.Normal, 1));
    }

    private sealed class Stop(CancellationTokenSource source) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => source.Cancel();
    }
}