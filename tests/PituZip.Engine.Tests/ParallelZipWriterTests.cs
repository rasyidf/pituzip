using System.Diagnostics;
using System.IO.Compression;

namespace PituZip.Engine.Tests;

public sealed class ParallelZipWriterTests : WriteTestBase
{
    private const int Piece = 10_000;
    private const int Megabyte = 1 << 20;

    private static CreateOptions Zip => new(Format("zip"));

    private sealed class Reporter(Action<OperationProgress> action) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => action(value);
    }

    [Fact]
    public void Writes_only_plain_zip_files_with_deflate()
    {
        Assert.NotNull(ParallelZipWriter.LevelFor(Zip));
        Assert.NotNull(ParallelZipWriter.LevelFor(Zip with { Method = CompressionMethod.Deflate, Threads = 2, Parameters = " " }));

        Assert.All(
            [
                new CreateOptions(Format("7z")),
                new CreateOptions(Format("gzip")),
                Zip with { Method = CompressionMethod.Deflate64 },
                Zip with { Strength = CompressionStrength.Store },
                Zip with { Password = Password },
                Zip with { VolumeBytes = Megabyte },
                Zip with { Parameters = "fb=64" },
                Zip with { WordSize = 64 },
            ],
            options => Assert.Null(ParallelZipWriter.LevelFor(options)));
    }

    [Theory]
    [InlineData(CompressionStrength.Fastest, 6)]
    [InlineData(CompressionStrength.Fast, 6)]
    [InlineData(CompressionStrength.Normal, 9)]
    [InlineData(CompressionStrength.Maximum, null)]
    [InlineData(CompressionStrength.Ultra, null)]
    public void Each_strength_has_a_level_or_stays_with_the_library(CompressionStrength strength, int? level) =>
        Assert.Equal(level, ParallelZipWriter.LevelFor(Zip with { Strength = strength }));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(Piece - 1)]
    [InlineData(Piece)]
    [InlineData(Piece + 1)]
    [InlineData(Piece * 7)]
    [InlineData(Piece * 50 + 123)]
    public void Files_of_any_size_are_the_same_in_all_readers(int size)
    {
        byte[] text = [.. Enumerable.Range(0, size).Select(i => (byte)('a' + i * i % 23))];
        byte[] random = Random(size);
        WriteBytes("text.txt", text);
        WriteBytes("random.bin", random);

        Assert.Empty(WritePieces(SourceScan.Run([Source]).Items));

        using (ZipArchive archive = ZipFile.OpenRead(Archive("zip")))
        {
            Assert.Equal(text, Read(archive, "src/text.txt"));
            Assert.Equal(random, Read(archive, "src/random.bin"));
        }

        AssertReadable(Archive("zip"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(9)]
    public void Random_data_hardly_grows(int level)
    {
        WriteBytes("random.bin", Random(Megabyte));
        WritePieces(SourceScan.Run([Source]).Items, level, pieceBytes: 200_000);
        Assert.InRange(new FileInfo(Archive("zip")).Length, Megabyte, Megabyte * 1.001);
        AssertReadable(Archive("zip"));
    }

    [Fact]
    public void Items_have_the_same_details_as_those_of_the_library()
    {
        CreateSample("zip");
        string script = WriteSource("run.sh", "#!/bin/sh");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // Finer than the seconds that a zip file can always hold.
        File.SetLastWriteTimeUtc(script, new DateTime(2021, 3, 4, 5, 6, 7, DateTimeKind.Utc).AddTicks(1_234_567));
        File.SetLastWriteTimeUtc(WriteSource("old.txt", "old"), new DateTime(1975, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        WriteSource("text.txt", new string('x', 5000));
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        string other = Path.Combine(Root, "library.zip");
        Library.Create(other, items, Zip with { Parameters = "x=5" });
        Library.Create(Archive("zip"), items, Zip, overwrite: true);

        using SevenZipArchive expected = Library.Open(other);
        using SevenZipArchive actual = Library.Open(Archive("zip"));
        Assert.Equal(expected.Entries.Select(e => e with { PackedSize = 0 }), actual.Entries.Select(e => e with { PackedSize = 0 }));
        AssertReadable(Archive("zip"));
    }

    [Fact]
    public void An_archive_without_items_can_be_opened()
    {
        Library.Create(Archive("zip"), [], Zip);
        using SevenZipArchive archive = Library.Open(Archive("zip"));
        Assert.Empty(archive.Entries);
    }

    [Fact]
    public void Progress_names_the_current_file_and_ends_at_the_total()
    {
        WriteBytes("a.bin", Random(5 * Megabyte + 1));
        WriteBytes("b.bin", Random(100));
        WriteBytes("c.bin", Random(3 * Megabyte));
        var reports = new List<OperationProgress>();
        Library.Create(Archive("zip"), SourceScan.Run([Source]).Items, Zip, progress: new Reporter(reports.Add));

        ulong total = 8 * Megabyte + 101;
        Assert.All(reports, r => Assert.Equal(total, r.Total));
        Assert.Equal(reports.Select(r => r.Completed).Order(), reports.Select(r => r.Completed));
        Assert.Equal(total, reports[^1].Completed);
        OperationProgress[] first = [.. reports.Where(r => r.CurrentPath == "src/a.bin")];
        Assert.Equal(6, first.Length);
        Assert.All(first, r => Assert.Equal(5ul * Megabyte + 1, r.CurrentTotal));
        Assert.Equal(first[0].CurrentTotal, first[^1].CurrentCompleted);
        Assert.Contains(reports, r => r is { CurrentPath: "src/b.bin", CurrentCompleted: 100, CurrentTotal: 100 });
    }

    [Fact]
    public async Task Work_stops_while_the_progress_receiver_waits_and_then_goes_on()
    {
        byte[] data = Random(200 * Piece);
        WriteBytes("a.bin", data);
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        using var gate = new ManualResetEventSlim(false);
        using var reached = new ManualResetEventSlim(false);
        int reports = 0;
        var progress = new Reporter(p =>
        {
            if (Interlocked.Increment(ref reports) == 5)
            {
                reached.Set();
                gate.Wait();
            }
        });

        using var output = new MemoryStream();
        Task task = Task.Run(() => ParallelZipWriter.Write(output, items, 6, 2, progress, default, Piece));
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30)));
        long written = output.Length;
        await Task.Delay(100);
        Assert.Equal((5, written), (Volatile.Read(ref reports), output.Length));
        Assert.False(task.IsCompleted);

        gate.Set();
        await task;
        using var archive = new ZipArchive(output);
        Assert.Equal(data, Read(archive, "src/a.bin"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stopping_keeps_the_old_archive_and_leaves_nothing_behind(bool cancel)
    {
        WriteBytes("a.bin", Random(20 * Megabyte));
        File.WriteAllText(Archive("zip"), "mine");
        using var source = new CancellationTokenSource();
        int reports = 0;
        var progress = new Reporter(_ =>
        {
            if (++reports < 3)
            {
                return;
            }

            if (!cancel)
            {
                throw new InvalidOperationException("boom");
            }

            source.Cancel();
        });

        Action create = () => Library.Create(Archive("zip"), SourceScan.Run([Source]).Items, Zip, overwrite: true, progress, source.Token);
        if (cancel)
        {
            Assert.ThrowsAny<OperationCanceledException>(create);
        }
        else
        {
            Assert.Equal("boom", Assert.Throws<InvalidOperationException>(create).Message);
        }

        Assert.Equal(3, reports);
        Assert.Equal("mine", File.ReadAllText(Archive("zip")));
        AssertNoLeftovers();
    }

    [Fact]
    public void A_complete_archive_replaces_the_old_one()
    {
        WriteSource("a.txt", "a");
        File.WriteAllText(Archive("zip"), "mine");
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        Assert.Throws<IOException>(() => Library.Create(Archive("zip"), items, Zip));
        Assert.Equal("mine", File.ReadAllText(Archive("zip")));

        Assert.True(Library.Create(Archive("zip"), items, Zip, overwrite: true).IsSuccess);
        AssertReadable(Archive("zip"));
        AssertNoLeftovers();
    }

    [Fact]
    public void Files_that_cannot_be_opened_are_reported_and_the_rest_is_added()
    {
        WriteSource("a.txt", "a");
        string small = WriteSource("b.txt", "b");
        string large = WriteBytes("c.bin", Random(3 * Megabyte));
        WriteSource("d.txt", "d");
        string locked = WriteSource("e.txt", "e");
        List<string> unreadable = [large, small];
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        File.Delete(small);
        File.Delete(large);
        if (!OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess)
        {
            File.SetUnixFileMode(locked, UnixFileMode.None);
            unreadable.Add(locked);
        }

        var reports = new List<OperationProgress>();
        OperationSummary summary = Library.Create(Archive("zip"), items, Zip, progress: new Reporter(reports.Add));

        Assert.Equal(unreadable.Order(), summary.Issues.Select(i => i.Path).Order());
        Assert.All(summary.Issues, i => Assert.Equal(EntryStatus.ReadError, i.Status));
        Assert.Equal(items.Count - unreadable.Count, summary.SucceededCount);
        Assert.Equal(reports[^1].Total, reports[^1].Completed);
        using SevenZipArchive archive = Library.Open(Archive("zip"));
        Assert.Equal(summary.SucceededCount, archive.Entries.Count);
        AssertReadable(Archive("zip"));
    }

    [Fact]
    public void A_file_that_fails_midway_is_taken_out_again()
    {
        WriteSource("a.txt", "a");
        string cut = WriteBytes("b.bin", Random(40 * Megabyte));
        WriteBytes("c.bin", Random(2 * Megabyte));
        var progress = new Reporter(p =>
        {
            if (p is { CurrentPath: "src/b.bin", CurrentCompleted: Megabyte })
            {
                using FileStream file = File.Open(cut, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                file.SetLength(10);
            }
        });

        OperationSummary summary = Library.Create(Archive("zip"), SourceScan.Run([Source]).Items, Zip with { Threads = 1 }, progress: progress);

        EntryIssue issue = Assert.Single(summary.Issues);
        Assert.Equal((cut, EntryStatus.ReadError), (issue.Path, issue.Status));
        using SevenZipArchive archive = Library.Open(Archive("zip"));
        Assert.Equal(["src", "src/a.txt", "src/c.bin"], Paths(archive));
        Assert.InRange(new FileInfo(Archive("zip")).Length, 2 * Megabyte, 2 * Megabyte + 2000);
        AssertReadable(Archive("zip"));
    }

    [Fact]
    public void Parts_read_after_the_one_that_failed_do_not_get_into_another_file()
    {
        byte[] first = Random(3 * Piece);
        WriteBytes("a.bin", first);
        string damaged = WriteBytes("b.bin", Random(8 * Piece));
        WriteBytes("c.bin", first);
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        using var laterPartWasRead = new ManualResetEventSlim(false);
        using var output = new MemoryStream();

        // Like a bad sector: only the second piece fails, and the third one is ready before that.
        IReadOnlyCollection<EntryIssue> issues = ParallelZipWriter.Write(output, items, 6, 4, null, default, Piece, (file, target, offset) =>
        {
            bool isDamaged = RandomAccess.GetLength(file) == 8 * Piece;
            if (isDamaged && offset == Piece)
            {
                Assert.True(laterPartWasRead.Wait(TimeSpan.FromSeconds(30)));
                throw new IOException("bad sector");
            }

            int count = RandomAccess.Read(file, target, offset);
            if (isDamaged && offset == 2 * Piece)
            {
                laterPartWasRead.Set();
            }

            return count;
        });

        Assert.Equal((damaged, "bad sector"), (Assert.Single(issues).Path, issues.Single().Message));
        File.WriteAllBytes(Archive("zip"), output.ToArray());
        AssertReadable(Archive("zip"));
        using ZipArchive archive = ZipFile.OpenRead(Archive("zip"));
        Assert.Equal(["src/", "src/a.bin", "src/c.bin"], archive.Entries.Select(e => e.FullName));
        Assert.Equal(first, Read(archive, "src/a.bin"));
        Assert.Equal(first, Read(archive, "src/c.bin"));
    }

    [Theory]
    [InlineData("back\\slash.txt")]
    [InlineData("u\u0308ni.txt")]
    [InlineData("\u00fcni \ud83d\ude00.txt")]
    [InlineData("colon:star*.txt")]
    public void Unusual_names_are_the_same_as_those_of_the_library(string name)
    {
        // Windows does not allow all of these names.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        WriteSource(name, "x");
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        string other = Path.Combine(Root, "library.zip");
        Library.Create(other, items, Zip with { Parameters = "x=5" });
        Library.Create(Archive("zip"), items, Zip);

        using ZipArchive expected = ZipFile.OpenRead(other);
        using ZipArchive actual = ZipFile.OpenRead(Archive("zip"));
        Assert.Equal(expected.Entries.Select(e => e.FullName), actual.Entries.Select(e => e.FullName));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(3 * Megabyte)]
    public void Files_that_changed_since_the_scan_are_added_up_to_their_old_size(int size)
    {
        string shorter = WriteBytes("shorter.bin", Random(size));
        string longer = WriteBytes("longer.bin", Random(size));
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        File.WriteAllBytes(shorter, Random(size / 3));
        File.WriteAllBytes(longer, Random(size * 2));

        Assert.True(Library.Create(Archive("zip"), items, Zip).IsSuccess);
        using ZipArchive archive = ZipFile.OpenRead(Archive("zip"));
        Assert.Equal(Random(size / 3), Read(archive, "src/shorter.bin"));
        Assert.Equal(Random(size * 2)[..size], Read(archive, "src/longer.bin"));
    }

    [Fact]
    public void Links_are_stored_as_links()
    {
        string target = WriteBytes("a.bin", Random(2 * Megabyte));
        File.CreateSymbolicLink(Path.Combine(Source, "link.bin"), target);
        SourceScan scan = SourceScan.Run([Source]);

        Assert.Empty(scan.Issues);
        Assert.True(Library.Create(Archive("zip"), scan.Items, Zip).IsSuccess);
        using SevenZipArchive archive = Library.Open(Archive("zip"));
        Assert.Equal(["src", "src/a.bin", "src/link.bin"], Paths(archive));
        Assert.True(Find(archive, "src/link.bin").IsLink);
    }

    [Fact]
    public void The_number_of_threads_follows_the_setting_and_does_not_change_the_result()
    {
        Assert.Equal(3, ParallelZipWriter.ThreadsFor(Zip with { Threads = 3 }));
        Assert.Equal(Environment.ProcessorCount, ParallelZipWriter.ThreadsFor(Zip));

        WriteBytes("a.txt", [.. Enumerable.Range(0, 50 * Piece).Select(i => (byte)('a' + i * i % 23))]);
        WriteSource("b.txt", "b");
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        WritePieces(items, threads: 1);
        byte[] one = File.ReadAllBytes(Archive("zip"));
        WritePieces(items, threads: 8);
        Assert.Equal(one, File.ReadAllBytes(Archive("zip")));
    }

    private static byte[] Random(int size)
    {
        var data = new byte[size];
        new Random(1).NextBytes(data);
        return data;
    }

    private static byte[] Read(ZipArchive archive, string name)
    {
        using Stream stream = archive.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private string WriteBytes(string name, byte[] content)
    {
        string path = WriteSource(name, "");
        File.WriteAllBytes(path, content);
        return path;
    }

    private IReadOnlyCollection<EntryIssue> WritePieces(IReadOnlyList<SourceItem> items, int level = 6, int threads = 4, int pieceBytes = Piece)
    {
        using FileStream output = File.Create(Archive("zip"));
        return ParallelZipWriter.Write(output, items, level, threads, null, default, pieceBytes);
    }

    /// <summary>Tests an archive with the 7-Zip library, and with unzip if the computer has it.</summary>
    private static void AssertReadable(string path)
    {
        using SevenZipArchive archive = Library.Open(path);
        Assert.False(archive.HasErrors);
        Assert.True(archive.Test().IsSuccess);
        if (!File.Exists("/usr/bin/unzip"))
        {
            return;
        }

        using var unzip = Process.Start(new ProcessStartInfo("/usr/bin/unzip", ["-tqq", path]) { RedirectStandardOutput = true })!;
        string text = unzip.StandardOutput.ReadToEnd();
        unzip.WaitForExit();
        Assert.True(unzip.ExitCode == 0, text);
    }
}