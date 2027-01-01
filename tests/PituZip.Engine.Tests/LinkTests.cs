using System.Formats.Tar;

namespace PituZip.Engine.Tests;

/// <summary>Symbolic links: stored as links, restored as links, and never a way out of the destination.</summary>
public sealed class LinkTests : WriteTestBase
{
    [Theory]
    [InlineData("7z", null)]
    [InlineData("7z", "secret")]
    [InlineData("zip", null)]
    [InlineData("zip", "secret")]
    [InlineData("tar", null)]
    public void Links_come_back_as_they_were(string format, string? password)
    {
        WriteSource("dir/a.txt", "alpha");
        File.CreateSymbolicLink(Path.Combine(Source, "file-link"), Native("dir/a.txt"));
        Directory.CreateSymbolicLink(Path.Combine(Source, "folder-link"), "dir");
        File.CreateSymbolicLink(Path.Combine(Source, "dir", "ünï"), Native("../missing.txt"));
        SourceScan scan = SourceScan.Run([Source]);
        Assert.Empty(scan.Issues);
        Assert.True(Library.Create(Archive(format), scan.Items, new CreateOptions(Format(format)) { Password = password }).IsSuccess);

        using SevenZipArchive archive = Library.Open(Archive(format), password);
        Assert.Equal(3, archive.Entries.Count(e => e.IsLink));
        Assert.True(archive.Test().IsSuccess);
        OperationSummary summary = archive.Extract(Output);
        Assert.Empty(summary.Issues);
        Assert.Equal(scan.Items.Count, summary.SucceededCount);
        Assert.Equal(Native("dir/a.txt"), new FileInfo(Path.Combine(Output, "src", "file-link")).LinkTarget);
        Assert.Equal("dir", new DirectoryInfo(Path.Combine(Output, "src", "folder-link")).LinkTarget);
        Assert.Equal(Native("../missing.txt"), new FileInfo(Path.Combine(Output, "src", "dir", "ünï")).LinkTarget);
        Assert.Equal("alpha", File.ReadAllText(Path.Combine(Output, "src", "folder-link", "a.txt")));
        AssertNoTemporaryFiles();
    }

    [Fact]
    public void Formats_without_links_report_them()
    {
        string file = WriteSource("a.txt", "alpha"), link = Path.Combine(Source, "link");
        File.CreateSymbolicLink(link, "a.txt");
        OperationSummary summary = Library.Create(Archive("wim"), SourceScan.Run([Source]).Items, new CreateOptions(Format("wim")));
        Assert.Equal((link, EntryStatus.LinkSkipped), (Assert.Single(summary.Issues).Path, summary.Issues[0].Status));
        Assert.Throws<SevenZipException>(() => Library.Create(Archive("gz"), SourceScan.Run([link]).Items, new CreateOptions(Format("gzip"))));
        Assert.Equal("alpha", File.ReadAllText(file));
    }

    [Theory]
    [InlineData(0, "a", true)]
    [InlineData(0, "./a/b", true)]
    [InlineData(1, "../a", true)]
    [InlineData(2, "../../a", true)]
    [InlineData(0, "..", false)]
    [InlineData(1, "../../a", false)]
    [InlineData(3, "a/../b", false)]
    [InlineData(3, "/etc/passwd", false)]
    [InlineData(3, "", false)]
    [InlineData(3, "a\0b", false)]
    public void Only_links_that_stay_inside_are_accepted(int depth, string target, bool expected)
    {
        Assert.Equal(expected, SafePath.StaysInside(depth, target, windows: false));
        Assert.Equal(expected, SafePath.StaysInside(depth, target, windows: true));
    }

    [Theory]
    [InlineData(@"C:\Windows")]
    [InlineData(@"\\server\share")]
    [InlineData(@"\??\C:\x")]
    [InlineData(@"..\..\x")]
    [InlineData("NUL")]
    public void Windows_has_more_ways_out(string target) => Assert.False(SafePath.StaysInside(1, target, windows: true));

    [Fact]
    public void Links_that_lead_out_are_left_out()
    {
        string outside = Directory.CreateDirectory(Path.Combine(Root, "outside")).FullName;
        string path = CreateTar("evil.tar",
            Link("up", "../outside"),
            Link("absolute", outside),
            Link("p/q/deep", "../.."),
            Link("chain", "p/q/deep/../outside"),
            new PaxTarEntry(TarEntryType.RegularFile, "good.txt") { DataStream = new MemoryStream(Text("good")) });
        using SevenZipArchive archive = Library.Open(path);
        OperationSummary summary = archive.Extract(Output);
        string[] refused = [.. summary.Issues.Where(i => i.Status == EntryStatus.LinkSkipped).Select(i => i.Path)];
        Assert.Equal(["absolute", "chain", "up"], refused.Order(StringComparer.Ordinal));
        Assert.True(File.Exists(Path.Combine(Output, "good.txt")));
        Assert.False(new FileInfo(Path.Combine(Output, "chain")).IsLink);
    }

    [Theory]
    [InlineData("tar")]
    [InlineData("zip")]
    [InlineData("7z")]
    public void Nothing_is_written_through_a_link_from_the_same_archive(string format)
    {
        string real = WriteSource("real/a.txt", "original"), evil = WriteSource("evil.txt", "evil");
        SourceItem file = SourceScan.Run([evil]).Items[0];
        SourceItem[] items =
        [
            .. SourceScan.Run([Path.GetDirectoryName(real)!]).Items,
            file with { ArchivePath = "link", Size = 4, LinkTarget = "real", UnixMode = (UnixFileMode)0x1FF },
        ];
        Library.Create(Archive(format), items, new CreateOptions(Format(format)));

        // The link is there from a first run, or from the user. A file below it must not go to the other folder.
        Directory.CreateDirectory(Path.Combine(Output, "real"));
        using (SevenZipArchive archive = Library.Open(Archive(format)))
        {
            Assert.True(archive.Extract(Output).IsSuccess);
        }

        string second = CreateTar("second.tar", new PaxTarEntry(TarEntryType.RegularFile, "link/a.txt") { DataStream = new MemoryStream(Text("evil")) });
        using SevenZipArchive attack = Library.Open(second);
        Assert.Equal(EntryStatus.UnsafePath, Assert.Single(attack.Extract(Output, overwrite: OverwriteMode.Overwrite).Issues).Status);
        Assert.Equal("original", File.ReadAllText(Path.Combine(Output, "real", "a.txt")));
    }

    [Fact]
    public void A_folder_wins_over_a_link_with_the_same_name()
    {
        string path = CreateTar("both.tar", Link("x", "good"),
            new PaxTarEntry(TarEntryType.RegularFile, "x/a.txt") { DataStream = new MemoryStream(Text("a")) });
        using SevenZipArchive archive = Library.Open(path);
        OperationSummary summary = archive.Extract(Output, overwrite: OverwriteMode.Overwrite);
        Assert.Equal(EntryStatus.AlreadyExists, Assert.Single(summary.Issues).Status);
        Assert.Equal("a", File.ReadAllText(Path.Combine(Output, "x", "a.txt")));
    }

    [Theory]
    [InlineData(OverwriteMode.Skip, "old", false)]
    [InlineData(OverwriteMode.Overwrite, null, false)]
    [InlineData(OverwriteMode.Rename, "old", true)]
    [InlineData(OverwriteMode.RenameExisting, null, true)]
    public void Existing_files_are_treated_as_with_files(OverwriteMode mode, string? kept, bool hasSecond)
    {
        string taken = Path.Combine(Output, "x.txt");
        Directory.CreateDirectory(Output);
        File.WriteAllText(taken, "old");
        using SevenZipArchive archive = Library.Open(CreateTar("a.tar", Link("x.txt", "target")));
        Assert.Equal(mode != OverwriteMode.Skip, archive.Extract(Output, overwrite: mode).IsSuccess);
        Assert.Equal(kept is null ? "target" : null, new FileInfo(taken).LinkTarget);
        string second = Path.Combine(Output, "x (1).txt");
        Assert.Equal(hasSecond && kept is not null ? "target" : null, new FileInfo(second).LinkTarget);
        Assert.Equal(hasSecond ? 2 : 1, Directory.GetFileSystemEntries(Output).Length);
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    [InlineData("tar")]
    public void A_link_can_be_added_and_stays_through_an_edit(string format)
    {
        string file = WriteSource("a.txt", "alpha"), link = Path.Combine(Source, "link");
        Library.Create(Archive(format), SourceScan.Run([file]).Items, new CreateOptions(Format(format)));
        File.CreateSymbolicLink(link, "a.txt");
        using (SevenZipArchive archive = Library.Open(Archive(format)))
        {
            Assert.True(archive.Update(new ArchiveEdit { Add = SourceScan.Run([link]).Items }).IsSuccess);
        }

        using (SevenZipArchive archive = Library.Open(Archive(format)))
        {
            archive.Update(new ArchiveEdit { Add = SourceScan.Run([WriteSource("b.txt", "beta")]).Items });
        }

        using SevenZipArchive updated = Library.Open(Archive(format));
        Assert.True(updated.Extract(Output).IsSuccess);
        Assert.Equal("a.txt", new FileInfo(Path.Combine(Output, "link")).LinkTarget);
    }

    [Theory]
    [InlineData("zip", "/usr/bin/unzip", "-q {0} -d {1}")]
    [InlineData("tar", "/usr/bin/tar", "-xf {0} -C {1}")]
    [InlineData("7z", "/usr/bin/bsdtar", "-xf {0} -C {1}")]
    public void Other_programs_read_the_links(string format, string program, string arguments)
    {
        if (!File.Exists(program))
        {
            return;
        }

        WriteSource("a.txt", "alpha");
        File.CreateSymbolicLink(Path.Combine(Source, "link"), "a.txt");
        Library.Create(Archive(format), SourceScan.Run([Source]).Items, new CreateOptions(Format(format)));
        Directory.CreateDirectory(Output);
        using var process = System.Diagnostics.Process.Start(program, string.Format(null, arguments, Archive(format), Output));
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        Assert.Equal("a.txt", new FileInfo(Path.Combine(Output, "src", "link")).LinkTarget);
    }

    private static string Native(string path) => path.Replace('/', Path.DirectorySeparatorChar);

    private static PaxTarEntry Link(string name, string target) => new(TarEntryType.SymbolicLink, name) { LinkName = target };

    private void AssertNoTemporaryFiles() =>
        Assert.Empty(Directory.EnumerateFileSystemEntries(Output, "*.7zpart", SearchOption.AllDirectories));
}