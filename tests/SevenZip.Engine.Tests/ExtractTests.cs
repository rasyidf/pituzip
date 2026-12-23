using System.Formats.Tar;

namespace SevenZip.Engine.Tests;

public sealed class ExtractTests : ArchiveTestBase
{
    [Fact]
    public void Extracts_everything()
    {
        using SevenZipArchive archive = Library.Open(Fixture("plain.7z"));
        OperationSummary summary = archive.Extract(Output);

        Assert.True(summary.IsSuccess);
        Assert.Equal(archive.Entries.Count, summary.SucceededCount);
        Assert.Equal(["docs/empty.txt", "docs/hello.txt", "docs/run.sh", "docs/ünï-文-😀.txt"], OutputFiles());
        Assert.Equal("hello\n", File.ReadAllText(Path.Combine(Output, "docs", "hello.txt")));
        Assert.True(Directory.Exists(Path.Combine(Output, "docs", "empty-dir")));
        Assert.Equal(2020, File.GetLastWriteTimeUtc(Path.Combine(Output, "docs", "hello.txt")).Year);
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(Path.Combine(Output, "docs", "run.sh")).HasFlag(UnixFileMode.UserExecute));
        }
    }

    [Fact]
    public void Extracts_only_selected_items_in_any_order()
    {
        using SevenZipArchive archive = Library.Open(Fixture("plain.7z"));
        ArchiveEntry[] selected = [.. archive.Entries.Where(e => e.Path.EndsWith("sh", StringComparison.Ordinal)
            || e.Path.EndsWith("hello.txt", StringComparison.Ordinal)).Reverse()];

        Assert.Equal(2, archive.Extract(Output, selected).SucceededCount);
        Assert.Equal(["docs/hello.txt", "docs/run.sh"], OutputFiles());
        Assert.Equal(0, archive.Extract(Output, []).SucceededCount);
    }

    [Theory]
    [InlineData(OverwriteMode.Skip, "old", null)]
    [InlineData(OverwriteMode.Overwrite, "new", null)]
    [InlineData(OverwriteMode.Rename, "old", "new")]
    public void Applies_overwrite_mode(OverwriteMode mode, string expected, string? expectedCopy)
    {
        string path = CreateZip("a.zip", ("a.txt", Text("new")));
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "a.txt"), "old");

        using SevenZipArchive archive = Library.Open(path);
        OperationSummary summary = archive.Extract(Output, overwrite: mode);

        Assert.Equal(expected, File.ReadAllText(Path.Combine(Output, "a.txt")));
        string copy = Path.Combine(Output, "a (1).txt");
        Assert.Equal(expectedCopy, File.Exists(copy) ? File.ReadAllText(copy) : null);
        Assert.Equal(mode == OverwriteMode.Skip ? [EntryStatus.AlreadyExists] : [], summary.Issues.Select(i => i.Status));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("ok/../../evil.txt")]
    [InlineData("/evil.txt")]
    public void Never_writes_outside_the_destination(string evilPath)
    {
        string path = CreateZip("evil.zip", (evilPath, Text("evil")), ("good.txt", Text("good")));
        using SevenZipArchive archive = Library.Open(path);
        archive.Extract(Output);

        Assert.Contains("good.txt", OutputFiles());
        Assert.False(File.Exists(Path.Combine(Root, "evil.txt")));
        Assert.False(File.Exists("/evil.txt"));
    }

    [Fact]
    public void Does_not_follow_links_out_of_the_destination()
    {
        string outside = Directory.CreateDirectory(Path.Combine(Root, "outside")).FullName;
        string path = CreateTar("links.tar",
            new PaxTarEntry(TarEntryType.SymbolicLink, "link") { LinkName = outside },
            new PaxTarEntry(TarEntryType.RegularFile, "link/evil.txt") { DataStream = new MemoryStream(Text("evil")) });

        using SevenZipArchive archive = Library.Open(path);
        OperationSummary summary = archive.Extract(Output);
        Assert.Contains(summary.Issues, i => i.Status == EntryStatus.LinkSkipped);
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside));

        Directory.Delete(Output, recursive: true);
        Directory.CreateDirectory(Output);
        Directory.CreateSymbolicLink(Path.Combine(Output, "link"), outside);
        summary = archive.Extract(Output, overwrite: OverwriteMode.Overwrite);
        Assert.Contains(summary.Issues, i => i.Status == EntryStatus.UnsafePath);
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
    }

    [Fact]
    public void A_blocked_item_does_not_stop_the_others()
    {
        string path = CreateZip("a.zip", ("a/b.txt", Text("b")), ("c.txt", Text("c")));
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "a"), "a file where a folder is needed");

        using SevenZipArchive archive = Library.Open(path);
        OperationSummary summary = archive.Extract(Output);
        Assert.Equal(EntryStatus.WriteError, Assert.Single(summary.Issues).Status);
        Assert.Equal(1, summary.SucceededCount);
        Assert.Equal(["a", "c.txt"], OutputFiles());
    }

    [Fact]
    public void Damaged_item_is_reported_and_keeps_the_existing_file()
    {
        byte[] content = new byte[100_000];
        new Random(1).NextBytes(content);
        string path = CreateZip("bad.zip", ("a.bin", content));
        byte[] bytes = File.ReadAllBytes(path);
        bytes[50_000] ^= 0xFF;
        File.WriteAllBytes(path, bytes);
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "a.bin"), "old");

        using SevenZipArchive archive = Library.Open(path);
        Assert.False(archive.Test().IsSuccess);
        OperationSummary summary = archive.Extract(Output, overwrite: OverwriteMode.Overwrite);

        Assert.Contains(Assert.Single(summary.Issues).Status, new[] { EntryStatus.CrcError, EntryStatus.DataError });
        Assert.Equal("old", File.ReadAllText(Path.Combine(Output, "a.bin")));
        Assert.Equal(["a.bin"], OutputFiles());
    }

    [Fact]
    public void Test_passes_without_writing()
    {
        using SevenZipArchive archive = Library.Open(Fixture("plain.7z"));
        OperationSummary summary = archive.Test();
        Assert.True(summary.IsSuccess);
        Assert.Equal(archive.Entries.Count, summary.SucceededCount);
        Assert.Empty(OutputFiles());
    }
}