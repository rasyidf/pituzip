namespace PituZip.Engine.Tests;

/// <summary>Comments, self-extracting files, and edits that only take newer files.</summary>
public sealed class ExtrasTests : WriteTestBase
{
    private const string Comment = "First line\nÜmläut, 文, 😀";

    private CreateOptions Options(string format) => new(Library.Formats.Single(f => f.Name == format));

    [Theory]
    [InlineData(CompressionStrength.Normal, null, null)]
    [InlineData(CompressionStrength.Ultra, null, null)]
    [InlineData(CompressionStrength.Normal, Password, null)]
    [InlineData(CompressionStrength.Normal, null, 64L)]
    public void A_new_zip_can_have_a_comment(CompressionStrength strength, string? password, long? volume)
    {
        string path = Path.Combine(Root, "new.zip");
        Library.Create(path, SourceScan.Run([WriteSource("a.txt", "alpha")]).Items,
            Options("zip") with { Strength = strength, Password = password, VolumeBytes = volume, Comment = Comment });
        using SevenZipArchive archive = Library.Open(volume is null ? path : SplitFile.PartPath(path, 1), password);
        Assert.Equal(Comment, archive.Comment);
        Assert.True(archive.Test().IsSuccess);
        Assert.Equal(volume is null ? 1 : SplitFile.FindParts(path).Count, archive.FilePaths.Count);
    }

    [Fact]
    public void A_comment_can_be_written_replaced_and_removed()
    {
        string path = CreateSample("zip", Password);
        byte[] before = File.ReadAllBytes(path);
        foreach (string comment in new[] { Comment, "short", new string('x', ushort.MaxValue), string.Empty })
        {
            using SevenZipArchive archive = Library.Open(path);
            Assert.True(archive.CanSetComment);
            archive.SetComment(comment);
            Assert.True(archive.IsClosed);
            using SevenZipArchive changed = Library.Open(path, Password);
            Assert.Equal(comment.Length == 0 ? null : comment, changed.Comment);
            Assert.True(changed.Test().IsSuccess);
        }

        // Nothing but the comment was touched.
        Assert.Equal(before, File.ReadAllBytes(path));
        AssertNoLeftovers();
    }

    [Fact]
    public void Edits_keep_the_comment_or_replace_it()
    {
        string path = CreateSample("zip");
        string extra = WriteSource("extra.txt", "extra");
        using (SevenZipArchive archive = Library.Open(path))
        {
            archive.SetComment(Comment);
        }

        using (SevenZipArchive archive = Library.Open(path))
        {
            archive.Update(new ArchiveEdit { Add = SourceScan.Run([extra]).Items });
        }

        using (SevenZipArchive archive = Library.Open(path))
        {
            Assert.Equal(Comment, archive.Comment);
            archive.Update(new ArchiveEdit { Add = SourceScan.Run([extra]).Items, Settings = new CompressionSettings { Comment = "new" } });
        }

        using SevenZipArchive updated = Library.Open(path);
        Assert.Equal("new", updated.Comment);
        Assert.True(updated.Test().IsSuccess);
    }

    [Fact]
    public void Wrong_comments_are_refused_and_change_nothing()
    {
        string path = CreateSample("zip");
        byte[] before = File.ReadAllBytes(path);
        using (SevenZipArchive archive = Library.Open(path))
        {
            Assert.Throws<SevenZipException>(() => archive.SetComment(new string('文', 30_000)));
            Assert.False(archive.IsClosed);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Assert.Throws<OperationCanceledException>(() => archive.SetComment("x", cancellationToken: cancelled.Token));
        }

        Assert.Equal(before, File.ReadAllBytes(path));
        using (SevenZipArchive other = Library.Open(CreateSample("7z")))
        {
            Assert.False(other.CanSetComment);
            Assert.Throws<SevenZipException>(() => other.SetComment("x"));
        }

        Assert.Throws<SevenZipException>(() => Library.Create(Path.Combine(Root, "x.7z"), [], Options("7z") with { Comment = "x" }));
        AssertNoLeftovers();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(Password, true)]
    public void A_self_extracting_file_is_a_program_with_an_archive_behind_it(string? password, bool encryptNames)
    {
        string path = Path.Combine(Root, "setup.exe");
        Library.Create(path, SourceScan.Run([WriteSource("dir/a.txt", "alpha")]).Items,
            Options("7z") with { SelfExtracting = true, Password = password, EncryptNames = encryptNames });
        byte[] module = File.ReadAllBytes(SelfExtractor.ModulePath!);
        byte[] file = File.ReadAllBytes(path);
        Assert.Equal(module, file[..module.Length]);
        Assert.Equal([0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C], file[module.Length..(module.Length + 6)]);

        using SevenZipArchive archive = Library.Open(path, password);
        Assert.Equal("7z", archive.Format.Name);
        Assert.False(archive.CanEdit);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal("alpha", ReadOutput("a.txt"));
        AssertNoLeftovers();
    }

    [Fact]
    public void Self_extracting_files_only_work_with_whole_7z_archives()
    {
        IReadOnlyList<SourceItem> items = SourceScan.Run([WriteSource("a.txt", "alpha")]).Items;
        string path = Path.Combine(Root, "x.exe");
        Assert.Throws<SevenZipException>(() => Library.Create(path, items, Options("zip") with { SelfExtracting = true }));
        Assert.Throws<SevenZipException>(() => Library.Create(path, items, Options("7z") with { SelfExtracting = true, VolumeBytes = 100_000 }));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void A_program_without_an_archive_still_opens_as_before()
    {
        using SevenZipArchive archive = Library.Open(SelfExtractor.ModulePath!);
        Assert.Equal("PE", archive.Format.Name);
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    [InlineData("tar")]
    public void Only_newer_files_can_be_taken(string format)
    {
        string old = WriteSource("in/old.txt", "old one"), same = WriteSource("in/same.txt", "same one"), newer = WriteSource("in/newer.txt", "newer one");
        string path = Path.Combine(Root, "a." + format);
        Library.Create(path, SourceScan.Run([old, same, newer]).Items, Options(format));
        File.WriteAllText(old, "old two");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-1));
        File.WriteAllText(newer, "newer two");
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddHours(1));
        string added = WriteSource("in/added.txt", "added");
        using (SevenZipArchive archive = Library.Open(path))
        {
            OperationSummary summary = archive.Update(new ArchiveEdit
            {
                Add = SourceScan.Run([old, same, newer, added]).Items,
                OnlyNewer = true,
                Settings = new CompressionSettings { Strength = CompressionStrength.Store },
            });
            Assert.Equal((2, true), (summary.SucceededCount, summary.IsSuccess));
        }

        using (SevenZipArchive archive = Library.Open(path))
        {
            Assert.True(archive.Extract(Output).IsSuccess);
            Assert.False(archive.Update(new ArchiveEdit { Add = SourceScan.Run([old, newer]).Items, OnlyNewer = true }).ArchiveReplaced);
        }

        Assert.Equal(["old one", "same one", "newer two", "added"], new[] { "old", "same", "newer", "added" }.Select(n => ReadOutput(n + ".txt")));
    }
}