namespace PituZip.Engine.Tests;

/// <summary>Getting the whole files out of a damaged archive.</summary>
public sealed class RescueTests : ArchiveTestBase
{
    private const int Files = 6;
    private const int FileSize = 20_000;

    private readonly Dictionary<string, byte[]> _content = [];

    private byte[] Create(string format, string? password = null)
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "src")).FullName;
        var random = new Random(1);
        for (int i = 0; i < Files; i++)
        {
            byte[] bytes = new byte[FileSize];
            random.NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(folder, $"f{i}.bin"), bytes);
            _content[$"f{i}.bin"] = bytes;
        }

        string path = Path.Combine(Root, "whole." + format);
        Library.Create(path, SourceScan.Run(Directory.GetFiles(folder).Order()).Items,
            new CreateOptions(Library.Formats.Single(f => f.Name == format)) { Password = password });
        return File.ReadAllBytes(path);
    }

    private (string[] Saved, OperationSummary Summary, bool HasErrors) Rescue(byte[] bytes, string format, string? password = null)
    {
        string path = Path.Combine(Root, "damaged." + format);
        File.WriteAllBytes(path, bytes);
        using SevenZipArchive archive = Library.Open(path, password);
        OperationSummary summary = archive.ExtractWhole(Output);
        string[] saved = OutputFiles();
        Assert.All(saved, f => Assert.Equal(_content[f], File.ReadAllBytes(Path.Combine(Output, f))));
        Assert.Equal(saved.Length, summary.SucceededCount);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        return (saved, summary, archive.HasErrors);
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("tar")]
    public void An_archive_that_was_cut_short_gives_every_whole_file(string format)
    {
        byte[] whole = Create(format);
        foreach (int percent in new[] { 20, 50, 75, 95 })
        {
            int length = whole.Length * percent / 100;
            int expected = _content.Values.Count(c => whole.AsSpan().IndexOf(c) is >= 0 and var start && start + c.Length <= length);
            (string[] saved, _, bool hasErrors) = Rescue(whole[..length], format);
            Assert.Equal((expected, true), (saved.Length, hasErrors));
            Directory.Delete(Output, recursive: true);
        }
    }

    [Theory]
    [InlineData("zip", null)]
    [InlineData("7z", null)]
    [InlineData("zip", "secret")]
    public void A_changed_byte_loses_only_the_file_it_is_in(string format, string? password)
    {
        byte[] bytes = Create(format, password);
        bytes[bytes.Length / 2] ^= 1;
        (string[] saved, OperationSummary summary, _) = Rescue(bytes, format, password);
        Assert.Equal(Files - 1, saved.Length);
        Assert.NotEqual(EntryStatus.WrongPassword, Assert.Single(summary.Issues).Status);
    }

    [Fact]
    public void A_zip_without_its_start_still_gives_the_rest()
    {
        byte[] bytes = Create("zip");
        bytes.AsSpan(0, 50).Clear();
        Assert.Equal(Files - 1, Rescue(bytes, "zip").Saved.Length);
    }

    [Fact]
    public void A_password_that_fits_nothing_is_no_damage()
    {
        byte[] bytes = Create("zip", "secret");
        Assert.Throws<ArchivePasswordException>(() => Rescue(bytes, "zip", "wrong"));
    }

    [Theory]
    [InlineData("7z", 2)]
    [InlineData("7z", 3)]
    [InlineData("zip", 2)]
    [InlineData("zip", 3)]
    public void A_missing_part_is_never_silent(string format, int missing)
    {
        byte[] whole = Create(format);
        string path = Path.Combine(Root, "parts." + format);
        byte[][] parts = [.. whole.Chunk(whole.Length / 3 + 1)];
        for (int number = 1; number <= parts.Length; number++)
        {
            File.WriteAllBytes(SplitFile.PartPath(path, number), parts[number - 1]);
        }

        using (SevenZipArchive archive = Library.Open(path + ".001"))
        {
            Assert.Equal((Files, false), (archive.Entries.Count, archive.HasErrors));
        }

        File.Delete(SplitFile.PartPath(path, missing));
        if (format == "7z")
        {
            // Its list is at the end. The parts must not turn up as one file that is whole.
            Assert.Throws<UnsupportedArchiveException>(() => Library.Open(path + ".001"));
            return;
        }

        using SevenZipArchive rest = Library.Open(path + ".001");
        Assert.True(rest.HasErrors);
        Assert.InRange(rest.ExtractWhole(Output).SucceededCount, 1, Files - 1);
        Assert.All(OutputFiles(), f => Assert.Equal(_content[f], File.ReadAllBytes(Path.Combine(Output, f))));
    }

    [Fact]
    public void Parts_of_other_files_are_still_joined()
    {
        byte[] text = [.. Enumerable.Repeat("plain text "u8.ToArray(), 100).SelectMany(t => t)];
        string path = Path.Combine(Root, "a.txt");
        File.WriteAllBytes(path + ".001", text[..600]);
        File.WriteAllBytes(path + ".002", text[600..]);
        using SevenZipArchive archive = Library.Open(path + ".001");
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal(text, File.ReadAllBytes(Path.Combine(Output, "a.txt")));
    }

    [Fact]
    public void The_rest_of_a_damaged_file_can_be_read()
    {
        byte[] content = new byte[50_000];
        new Random(1).NextBytes(content);
        string source = Path.Combine(Root, "a.tar"), path = Path.Combine(Root, "a.tar.gz"), rest = Path.Combine(Root, "rest");
        File.WriteAllBytes(source, content);
        Library.Create(path, SourceScan.Run([source]).Items, new CreateOptions(Library.Formats.Single(f => f.Name == "gzip")));
        using (SevenZipArchive whole = Library.Open(path))
        {
            Assert.True(whole.ExtractRest(whole.TarInside!, rest));
            Assert.Equal(content, File.ReadAllBytes(rest));
        }

        File.Delete(rest);
        File.WriteAllBytes(path, File.ReadAllBytes(path)[..30_000]);
        using SevenZipArchive archive = Library.Open(path);
        Assert.False(archive.ExtractRest(archive.TarInside!, rest));
        byte[] actual = File.ReadAllBytes(rest);
        Assert.InRange(actual.Length, 20_000, 30_000);
        Assert.Equal(content[..actual.Length], actual);
    }
}