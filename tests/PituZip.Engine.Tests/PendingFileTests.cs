namespace PituZip.Engine.Tests;

public sealed class PendingFileTests : ArchiveTestBase
{
    [Fact]
    public void Creates_a_known_folder_again_if_it_was_deleted()
    {
        string folder = Path.Combine(Output, "docs");
        var known = new HashSet<string>();
        using (PendingFile.Create(Path.Combine(folder, "a.txt"), OverwriteMode.Skip, null, known))
        {
        }

        Assert.Equal([folder], known);
        Directory.Delete(folder, recursive: true);
        using (PendingFile.Create(Path.Combine(folder, "b.txt"), OverwriteMode.Skip, null, known))
        {
            Assert.Single(Directory.GetFiles(folder));
        }

        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public void Commit_writes_buffered_data_before_it_sets_the_time()
    {
        string path = CreateZip("a.zip", ("a.txt", Text("short")));
        using SevenZipArchive archive = Library.Open(path);
        var time = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        ArchiveEntry entry = archive.Entries[0] with { ModifiedUtc = time, UnixMode = UnixFileMode.UserRead };
        string target = Path.Combine(Output, "a.txt");
        using (PendingFile file = PendingFile.Create(target, OverwriteMode.Skip, null, []))
        {
            file.Stream.Write(Text("short"));
            file.Commit(entry);
        }

        Assert.Equal("short", File.ReadAllText(target));
        Assert.Equal(time, File.GetLastWriteTimeUtc(target));
        Assert.Equal([target], Directory.GetFiles(Output));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead, File.GetUnixFileMode(target));
        }
    }
}