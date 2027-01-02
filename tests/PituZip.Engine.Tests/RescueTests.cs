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
}