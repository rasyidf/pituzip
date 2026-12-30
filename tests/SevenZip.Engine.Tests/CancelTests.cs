namespace SevenZip.Engine.Tests;

public sealed class CancelTests : ArchiveTestBase
{
    private sealed class Reporter(Action<OperationProgress> action) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => action(value);
    }

    private string CreateLargeZip()
    {
        var content = new byte[32 * 1024 * 1024];
        new Random(1).NextBytes(content);
        return CreateZip("large.zip", ("large.bin", content));
    }

    [Fact]
    public void Reports_progress()
    {
        var reports = new List<OperationProgress>();
        using SevenZipArchive archive = Library.Open(CreateLargeZip());
        archive.Test(progress: new Reporter(p => { lock (reports) { reports.Add(p); } }));

        Assert.Contains(reports, p => p.CurrentPath == "large.bin" && p.Completed > 0 && p.Completed < p.Total);
        Assert.Equal(32ul * 1024 * 1024, reports[^1].Total);
        Assert.Contains(reports, p => p.CurrentTotal == 32ul * 1024 * 1024 && p.CurrentCompleted > 0 && p.CurrentCompleted < p.CurrentTotal);
    }

    [Fact]
    public void Cancelling_midway_leaves_no_partial_file_and_archive_stays_usable()
    {
        using var source = new CancellationTokenSource();
        using SevenZipArchive archive = Library.Open(CreateLargeZip());
        var progress = new Reporter(p =>
        {
            if (p.Completed > 0)
            {
                source.Cancel();
            }
        });

        Assert.ThrowsAny<OperationCanceledException>(
            () => archive.Extract(Output, progress: progress, cancellationToken: source.Token));
        Assert.Empty(OutputFiles());
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal(["large.bin"], OutputFiles());
    }

    [Fact]
    public void An_exception_in_progress_reaches_the_caller()
    {
        using SevenZipArchive archive = Library.Open(CreateLargeZip());
        var progress = new Reporter(_ => throw new InvalidOperationException("boom"));
        Assert.Equal("boom", Assert.Throws<InvalidOperationException>(() => archive.Extract(Output, progress: progress)).Message);
        Assert.Empty(OutputFiles());
    }

    [Fact]
    public async Task Concurrent_calls_on_one_archive_take_turns()
    {
        using SevenZipArchive archive = Library.Open(Fixture("plain.7z"));
        OperationSummary[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => archive.Test())));
        Assert.All(results, r => Assert.True(r.IsSuccess));
    }
}