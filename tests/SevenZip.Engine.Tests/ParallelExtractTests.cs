namespace SevenZip.Engine.Tests;

/// <summary>Zip files are extracted on several threads. The result has to be the same as on one.</summary>
public sealed class ParallelExtractTests : WriteTestBase
{
    private const int Threads = 4;

    private sealed class Reporter(Action<OperationProgress> action) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => action(value);
    }

    private static readonly ExtractOptions Parallel = new() { Threads = Threads };

    private string CreateMany(int count = 40, int size = 50_000) =>
        CreateZip("many.zip", [("folder/", []), .. Enumerable.Range(0, count).Select(i => ($"folder/{i % 3}/{i}.bin", Random(i, size)))]);

    private static byte[] Random(int seed, int size)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private int CountShares(SevenZipArchive archive, ExtractOptions? options = null, bool test = false)
    {
        options ??= Parallel;
        string? destination = test ? null : Output;
        return ExtractShares.Divide(archive.Entries, archive.Format, archive.Password is not null, destination, options,
            new ExtractPlacement(archive.Entries, destination, options)).Length;
    }

    [Fact]
    public void Everything_is_extracted_once()
    {
        using SevenZipArchive archive = Library.Open(CreateMany());
        Assert.Equal(Threads, CountShares(archive));
        OperationSummary summary = archive.Extract(Output, Parallel);

        Assert.True(summary.IsSuccess);
        Assert.Equal(41, summary.SucceededCount);
        Assert.Equal(40, OutputFiles().Length);
        Assert.All(Enumerable.Range(0, 40), i => Assert.Equal(Random(i, 50_000), File.ReadAllBytes(Path.Combine(Output, $"folder/{i % 3}/{i}.bin"))));
        Assert.Equal(41, archive.Test().SucceededCount);
    }

    [Fact]
    public void Shares_hold_every_item_once_and_about_the_same_amount()
    {
        using SevenZipArchive archive = Library.Open(CreateMany());
        IReadOnlyList<ArchiveEntry>[] shares = ExtractShares.Divide(archive.Entries, archive.Format, false, null, Parallel,
            new ExtractPlacement(archive.Entries, null, Parallel));
        Assert.Equal(archive.Entries, shares.SelectMany(s => s).OrderBy(e => e.Index));
        Assert.All(shares, s => Assert.Equal(10, s.Count(e => !e.IsDirectory)));
    }

    [Fact]
    public void Progress_only_grows_and_comes_from_one_thread_at_a_time()
    {
        var reports = new List<OperationProgress>();
        int running = 0;
        bool overlapped = false;
        using SevenZipArchive archive = Library.Open(CreateMany());
        archive.Extract(Output, Parallel, progress: new Reporter(p =>
        {
            overlapped |= Interlocked.Increment(ref running) > 1;
            reports.Add(p);
            Interlocked.Decrement(ref running);
        }));

        Assert.False(overlapped);
        Assert.All(reports, p => Assert.Equal(40ul * 50_000, p.Total));
        Assert.Equal(reports.Select(p => p.Completed).Order(), reports.Select(p => p.Completed));
        Assert.Equal(reports[^1].Total, reports[^1].Completed);
        Assert.All(reports, p => Assert.True(p.CurrentCompleted <= 50_000));
    }

    [Fact]
    public void Cancelling_leaves_no_partial_files_and_the_archive_stays_usable()
    {
        using var source = new CancellationTokenSource();
        using SevenZipArchive archive = Library.Open(CreateMany(8, 4_000_000));
        var progress = new Reporter(p =>
        {
            if (p.Completed > 0)
            {
                source.Cancel();
            }
        });

        Assert.ThrowsAny<OperationCanceledException>(() => archive.Extract(Output, Parallel, progress: progress, cancellationToken: source.Token));
        AssertNoLeftovers();
        Assert.True(archive.Extract(Output, Parallel with { Overwrite = OverwriteMode.Overwrite }).IsSuccess);
        Assert.Equal(8, OutputFiles().Length);
    }

    [Fact]
    public void An_exception_on_one_thread_stops_all_and_reaches_the_caller()
    {
        using SevenZipArchive archive = Library.Open(CreateMany());
        var progress = new Reporter(_ => throw new InvalidOperationException("boom"));
        Assert.Equal("boom", Assert.Throws<InvalidOperationException>(() => archive.Extract(Output, Parallel, progress: progress)).Message);
        AssertNoLeftovers();
    }

    [Fact]
    public void Damaged_items_are_reported_in_order()
    {
        string path = CreateMany();
        byte[] bytes = File.ReadAllBytes(path);
        foreach (int item in new[] { 30, 3, 17 })
        {
            // Random data is stored almost as it is, so all items take about the same space.
            bytes[(int)((item + 0.5) * bytes.Length / 40)] ^= 0xFF;
        }

        File.WriteAllBytes(path, bytes);
        using SevenZipArchive archive = Library.Open(path);
        OperationSummary summary = archive.Extract(Output, Parallel);
        Assert.Equal(["folder/0/3.bin", "folder/2/17.bin", "folder/0/30.bin"], summary.Issues.Select(i => i.Path.Replace('\\', '/')));
        Assert.Equal(38, summary.SucceededCount);
        Assert.Equal(37, OutputFiles().Length);
    }

    [Theory]
    [InlineData("a.txt", "a.txt")]
    [InlineData("a.txt", "A.TXT")]
    [InlineData("\u00e9.txt", "e\u0301.txt")]
    [InlineData("a", "a/b.txt")]
    public void Items_that_want_the_same_place_are_extracted_in_order(string first, string second)
    {
        using SevenZipArchive archive = Library.Open(CreateZip("a.zip", (first, Text("1")), (second, Text("2")), ("other.txt", Text("3"))));
        Assert.Equal(1, CountShares(archive));
        Assert.Equal(3, CountShares(archive, test: true));
    }

    [Fact]
    public void Leaving_out_folders_can_make_names_clash()
    {
        using SevenZipArchive archive = Library.Open(CreateZip("a.zip", ("x/a.txt", Text("1")), ("y/a.txt", Text("2"))));
        ExtractOptions flat = Parallel with { Paths = PathMode.None, Overwrite = OverwriteMode.Overwrite };
        Assert.Equal(2, CountShares(archive));
        Assert.Equal(1, CountShares(archive, flat));
        archive.Extract(Output, flat);
        Assert.Equal("2", ReadOutput("a.txt"));
    }

    [Theory]
    [InlineData(OverwriteMode.Skip, Threads)]
    [InlineData(OverwriteMode.Overwrite, Threads)]
    [InlineData(OverwriteMode.Rename, 1)]
    [InlineData(OverwriteMode.RenameExisting, 1)]
    [InlineData(OverwriteMode.Ask, 1)]
    public void Existing_files_that_need_a_decision_are_handled_in_order(OverwriteMode mode, int expected)
    {
        using SevenZipArchive archive = Library.Open(CreateMany());
        ExtractOptions options = Parallel with { Overwrite = mode };
        Assert.Equal(Threads, CountShares(archive, options));
        archive.Extract(Output, options);
        Assert.Equal(expected, CountShares(archive, options));
    }

    [Theory]
    [InlineData("AES256")]
    [InlineData("ZipCrypto")]
    public void Passwords_work_on_every_thread(string encryption)
    {
        for (int i = 0; i < 20; i++)
        {
            WriteSource($"{i}.txt", new string('x', i * 100 + 1));
        }

        Library.Create(Archive("zip"), SourceScan.Run([Source]).Items, new CreateOptions(Format("zip")) { Password = Password, Encryption = encryption });
        using SevenZipArchive archive = Library.Open(Archive("zip"));
        Assert.Throws<ArchivePasswordException>(() => archive.Extract(Output, Parallel));

        archive.Password = "wrong";
        Assert.Equal(Threads, CountShares(archive));
        Assert.Equal(20, archive.Extract(Output, Parallel).Issues.Count);
        Assert.Empty(OutputFiles());

        archive.Password = Password;
        Assert.True(archive.Extract(Output, Parallel).IsSuccess);
        Assert.Equal(20, OutputFiles().Length);
    }

    [Theory]
    [InlineData("zip", CompressionMethod.Deflate, 3)]
    [InlineData("zip", CompressionMethod.BZip2, 3)]
    [InlineData("zip", CompressionMethod.Lzma, 1)]
    [InlineData("7z", CompressionMethod.Lzma2, 1)]
    public void Only_zip_methods_with_small_memory_use_several_threads(string format, CompressionMethod method, int expected)
    {
        foreach (string name in new[] { "a", "b", "c" })
        {
            WriteSource(name, string.Concat(Enumerable.Repeat(name + " text ", 1000)));
        }

        Library.Create(Archive(format), SourceScan.Run([Source]).Items, new CreateOptions(Format(format)) { Method = method });
        using SevenZipArchive archive = Library.Open(Archive(format));
        Assert.Equal(expected, CountShares(archive));
        Assert.True(archive.Extract(Output, Parallel).IsSuccess);
    }

    [Fact]
    public void Small_archives_use_one_thread_by_default()
    {
        using SevenZipArchive archive = Library.Open(CreateZip("a.zip", ("a.txt", Text("1")), ("b.txt", Text("2"))));
        Assert.Equal(1, CountShares(archive, new ExtractOptions()));
    }

    [Fact]
    public void A_replaced_archive_is_not_mixed_with_the_open_one()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // An open file cannot be replaced there.
        }

        using SevenZipArchive archive = Library.Open(CreateMany());
        string other = CreateZip("other.zip", [("folder/", []), .. Enumerable.Range(0, 40).Select(i => ($"folder/{i}.bin", Text("other")))]);
        File.Move(other, archive.FilePath, overwrite: true);

        Assert.True(archive.Extract(Output, Parallel).IsSuccess);
        Assert.Equal(Random(7, 50_000), File.ReadAllBytes(Path.Combine(Output, "folder/1/7.bin")));
        Assert.Equal(40, OutputFiles().Length);
    }
}