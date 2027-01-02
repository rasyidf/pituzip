namespace PituZip.Engine.Tests;

/// <summary>What comes out of a downloaded archive has to count as downloaded.</summary>
public sealed class DownloadMarkTests : ArchiveTestBase
{
    private static readonly string Mark = OperatingSystem.IsWindows()
        ? "[ZoneTransfer]\r\nZoneId=3\r\n" : "0083;65000000;Safari;";

    private string Marked(string path)
    {
        DownloadMark.Write(path, Mark);
        Assert.Equal(Mark, DownloadMark.Read(path));
        return path;
    }

    [MarkFact]
    public void Extracted_files_are_marked_like_the_archive()
    {
        string path = Marked(CreateZip("app.zip", ("Tool.app/run", Text("x")), ("Tool.app/deep/b", Text("y"))));
        string existing = Directory.CreateDirectory(Path.Combine(Output, "Tool.app")).FullName;
        using SevenZipArchive archive = Library.Open(path);
        Assert.Equal(2, archive.Extract(Output).SucceededCount);

        Assert.Equal(Mark, DownloadMark.Read(Path.Combine(existing, "run")));
        Assert.Equal(Mark, DownloadMark.Read(Path.Combine(existing, "deep", "b")));
        if (OperatingSystem.IsMacOS())
        {
            Assert.Equal(Mark, DownloadMark.Read(Path.Combine(existing, "deep")));
        }

        // Folders of the user are not from the internet.
        Assert.Null(DownloadMark.Read(existing));
        Assert.Null(DownloadMark.Read(Output));
    }

    [MarkFact(onlyMac: true)]
    public void A_new_app_folder_is_marked()
    {
        using SevenZipArchive archive = Library.Open(Marked(CreateZip("app.zip", ("Tool.app/run", Text("x")))));
        archive.Extract(Output);
        Assert.Equal(Mark, DownloadMark.Read(Path.Combine(Output, "Tool.app")));
    }

    [MarkFact]
    public void Read_only_files_are_marked_and_keep_their_time()
    {
        string source = Directory.CreateDirectory(Path.Combine(Root, "source")).FullName;
        string file = Path.Combine(source, "locked");
        File.WriteAllText(file, "x");
        var time = new DateTime(2020, 5, 4, 10, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, time);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead);
        }

        string path = Path.Combine(Root, "x.7z");
        Library.Create(path, SourceScan.Run([file]).Items, new CreateOptions(Library.Formats.Single(f => f.Name == "7z")));
        using SevenZipArchive archive = Library.Open(Marked(path));
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal(Mark, DownloadMark.Read(Path.Combine(Output, "locked")));
        Assert.Equal(time, File.GetLastWriteTimeUtc(Path.Combine(Output, "locked")));
    }

    [Fact]
    public void Without_a_mark_nothing_is_marked()
    {
        using SevenZipArchive archive = Library.Open(CreateZip("a.zip", ("d/a", Text("x"))));
        archive.Extract(Output);
        Assert.Null(DownloadMark.Read(Path.Combine(Output, "d", "a")));
    }

    [MarkFact]
    public void An_edited_archive_stays_marked()
    {
        string path = Marked(CreateZip("a.zip", ("a", Text("x")), ("b", Text("y"))));
        using (SevenZipArchive archive = Library.Open(path))
        {
            Assert.True(archive.Update(new ArchiveEdit { Delete = [archive.Entries[0]] }).ArchiveReplaced);
        }

        Assert.Equal(Mark, DownloadMark.Read(path));
    }

    [Theory]
    [InlineData("00c3;65000000;Safari;ID", "0083;65000000;Safari;ID")]
    [InlineData("0083;65000000;Safari;ID", "0083;65000000;Safari;ID")]
    [InlineData("odd", "odd")]
    public void Approval_of_the_archive_does_not_carry_over(string quarantine, string expected) =>
        Assert.Equal(expected, DownloadMark.WithoutApproval(quarantine));

    [Fact]
    public void Only_the_zone_is_copied_on_Windows()
    {
        Assert.Equal("[ZoneTransfer]\r\nZoneId=3\r\n",
            DownloadMark.ZoneOnly("[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://example.com/private\r\nHostUrl=https://example.com/a.zip\r\n"));
        Assert.Null(DownloadMark.ZoneOnly("nothing here"));
    }

    /// <summary>A test for the systems that have such a mark.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class MarkFactAttribute : FactAttribute
    {
        public MarkFactAttribute(bool onlyMac = false)
        {
            if (!OperatingSystem.IsMacOS() && (onlyMac || !OperatingSystem.IsWindows()))
            {
                Skip = "This system has no such mark.";
            }
        }
    }
}