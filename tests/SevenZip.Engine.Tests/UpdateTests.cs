namespace SevenZip.Engine.Tests;

public sealed class UpdateTests : WriteTestBase
{
    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    [InlineData("tar")]
    public void Adds_replaces_renames_and_deletes_together(string format)
    {
        string path = CreateSample(format);
        string replacement = WriteSource("new/a.txt", "alpha two");
        string extra = WriteSource("new/extra.txt", "extra");
        using (SevenZipArchive archive = Library.Open(path))
        {
            OperationSummary summary = archive.Update(new ArchiveEdit
            {
                Add = SourceScan.Run([replacement, extra], "src").Items,
                Delete = [Find(archive, "src/empty.txt")],
                Rename = new Dictionary<ArchiveEntry, string> { [Find(archive, "src/sub/b.txt")] = "src/sub/renamed.txt" },
            });
            Assert.True(summary.IsSuccess);
            Assert.True(summary.ArchiveReplaced);
            Assert.Equal(4, summary.SucceededCount);
            Assert.True(archive.IsClosed);
        }

        using SevenZipArchive updated = Library.Open(path);
        Assert.Equal(["src", "src/a.txt", "src/empty-dir", "src/extra.txt", "src/sub", "src/sub/renamed.txt", "src/sub/ünï-文-😀.txt"],
            Paths(updated));
        Assert.True(updated.Extract(Output).IsSuccess);
        Assert.Equal("alpha two", ReadOutput("src/a.txt"));
        Assert.Equal("beta", ReadOutput("src/sub/renamed.txt"));
        Assert.Equal("unicode", ReadOutput("src/sub/ünï-文-😀.txt"));
        AssertNoLeftovers();
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    public void Can_be_emptied_and_filled_again(string format)
    {
        string path = CreateSample(format);
        using (SevenZipArchive archive = Library.Open(path))
        {
            archive.Update(new ArchiveEdit { Delete = [.. archive.Entries] });
        }

        using (SevenZipArchive archive = Library.Open(path))
        {
            Assert.Empty(archive.Entries);
            Assert.True(archive.CanEdit);
            archive.Update(new ArchiveEdit { Add = SourceScan.Run([WriteSource("a.txt", "again")]).Items });
        }

        using SevenZipArchive filled = Library.Open(path);
        filled.Extract(Output);
        Assert.Equal("again", ReadOutput("a.txt"));
    }

    [Theory]
    [InlineData("7z", false)]
    [InlineData("7z", true)]
    [InlineData("zip", false)]
    public void Editing_keeps_the_archive_encrypted(string format, bool encryptNames)
    {
        string path = CreateSample(format, Password, encryptNames);
        string extra = WriteSource("extra.txt", "extra");
        using (SevenZipArchive archive = Library.Open(path, encryptNames ? Password : null))
        {
            byte[] before = File.ReadAllBytes(path);
            var edit = new ArchiveEdit { Add = SourceScan.Run([extra]).Items, Delete = [Find(archive, "src/a.txt")] };
            archive.Password = null;
            Assert.False(Assert.Throws<ArchivePasswordException>(() => archive.Update(edit)).WasProvided);
            archive.Password = "wrong";
            Assert.True(Assert.Throws<ArchivePasswordException>(() => archive.Update(edit)).WasProvided);
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.False(archive.IsClosed);
            archive.Password = Password;
            Assert.True(archive.Update(edit).IsSuccess);
        }

        if (encryptNames)
        {
            Assert.Throws<ArchivePasswordException>(() => Library.Open(path));
        }

        using SevenZipArchive updated = Library.Open(path, Password);
        Assert.All(updated.Entries.Where(e => e.Size > 0), e => Assert.True(e.IsEncrypted));
        Assert.True(updated.Test().IsSuccess);
        Assert.Contains("extra.txt", Paths(updated));
        Assert.DoesNotContain("src/a.txt", Paths(updated));
    }

    [Fact]
    public void Refuses_names_that_are_taken_or_unsafe()
    {
        string path = CreateSample("zip");
        byte[] before = File.ReadAllBytes(path);
        using SevenZipArchive archive = Library.Open(path);
        foreach (string name in new[] { "src/empty.txt", "../x", "/x", "", "src/sub" })
        {
            Assert.Throws<SevenZipException>(() => archive.Update(new ArchiveEdit
            {
                Rename = new Dictionary<ArchiveEntry, string> { [Find(archive, "src/a.txt")] = name },
            }));
        }

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.True(archive.Test().IsSuccess);
    }

    [Fact]
    public void Reports_additions_that_clash()
    {
        string path = CreateSample("zip");
        string fileNamedSub = WriteSource("x/sub", "file");
        WriteSource("y/a.txt/inner.txt", "inner");
        string first = WriteSource("1/same.txt", "1");
        string second = WriteSource("2/same.txt", "2");
        using (SevenZipArchive archive = Library.Open(path))
        {
            OperationSummary summary = archive.Update(new ArchiveEdit
            {
                Add = SourceScan.Run([fileNamedSub, Path.Combine(Source, "y", "a.txt"), first, second], "src").Items,
            });
            Assert.Equal(["src/sub", "src/a.txt", "src/a.txt/inner.txt", "src/same.txt"], summary.Issues.Select(i => i.Path));
            Assert.All(summary.Issues, i => Assert.Equal(EntryStatus.AlreadyExists, i.Status));
            Assert.Equal(1, summary.SucceededCount);
        }

        using SevenZipArchive updated = Library.Open(path);
        updated.Extract(Output);
        Assert.Equal("1", ReadOutput("src/same.txt"));
        Assert.Equal("alpha", ReadOutput("src/a.txt"));
    }

    [Fact]
    public void Refuses_to_empty_a_tar()
    {
        string path = CreateSample("tar");
        byte[] before = File.ReadAllBytes(path);
        using SevenZipArchive archive = Library.Open(path);
        Assert.Contains("cannot be empty", Assert.Throws<SevenZipException>(
            () => archive.Update(new ArchiveEdit { Delete = [.. archive.Entries] })).Message);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Nothing_to_do_leaves_the_file_and_archive_open()
    {
        using SevenZipArchive archive = Library.Open(CreateSample("7z"));
        Assert.False(archive.Update(new ArchiveEdit()).ArchiveReplaced);
        Assert.False(archive.IsClosed);
    }

    [Fact]
    public void Refuses_archives_with_extra_data_and_other_formats()
    {
        string path = CreateSample("7z");
        string stub = Path.Combine(Root, "sfx.7z");
        File.WriteAllBytes(stub, [.. new byte[600], 1, .. File.ReadAllBytes(path)]);
        string tail = Path.Combine(Root, "tail.7z");
        File.WriteAllBytes(tail, [.. File.ReadAllBytes(path), 1, 2, 3]);
        foreach (string special in new[] { tail, stub })
        {
            using SevenZipArchive archive = Library.Open(special);
            Assert.False(archive.CanEdit);
            Assert.Throws<SevenZipException>(() => archive.Update(new ArchiveEdit { Delete = [archive.Entries[0]] }));
        }
    }

    [Fact]
    public void Refuses_when_another_program_changed_the_file()
    {
        string path = CreateSample("zip");
        using SevenZipArchive archive = Library.Open(path);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
        Assert.Contains("another program", Assert.Throws<SevenZipException>(
            () => archive.Update(new ArchiveEdit { Delete = [archive.Entries[0]] })).Message);
    }

    [Fact]
    public void Keeps_permissions_and_updates_through_a_link()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string path = CreateSample("7z");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        string link = Path.Combine(Root, "link.7z");
        File.CreateSymbolicLink(link, path);
        using (SevenZipArchive archive = Library.Open(link))
        {
            archive.Update(new ArchiveEdit { Delete = [Find(archive, "src/a.txt")] });
        }

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        using SevenZipArchive updated = Library.Open(path);
        Assert.DoesNotContain("src/a.txt", Paths(updated));
    }

    [Fact]
    public void Edits_an_archive_made_by_the_system_tar()
    {
        string path = CreateTar("system.tar",
            new System.Formats.Tar.PaxTarEntry(System.Formats.Tar.TarEntryType.SymbolicLink, "link") { LinkName = "file.txt" },
            new System.Formats.Tar.PaxTarEntry(System.Formats.Tar.TarEntryType.RegularFile, "file.txt") { DataStream = new MemoryStream(Text("x")) });
        using (SevenZipArchive archive = Library.Open(path))
        {
            Assert.True(archive.CanEdit);
            archive.Update(new ArchiveEdit { Rename = new Dictionary<ArchiveEntry, string> { [Find(archive, "file.txt")] = "new.txt" } });
        }

        using SevenZipArchive updated = Library.Open(path);
        Assert.Equal(["link", "new.txt"], Paths(updated));
        Assert.True(Find(updated, "link").IsLink);
    }
}