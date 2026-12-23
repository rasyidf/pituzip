namespace SevenZip.Engine.Tests;

public sealed class RarTests : ArchiveTestBase
{
    private static readonly byte[] Content = [.. Enumerable.Range(0, 10_000).Select(i => (byte)(i * 7))];

    private string[] CreateParts(params string[] names)
    {
        string[] paths = [.. names.Select(n => Path.Combine(Root, n))];
        RarBuilder.WriteParts(paths, "docs/big.bin", Content);
        return paths;
    }

    [Fact]
    public void Lists_and_extracts_a_rar_file()
    {
        string path = Path.Combine(Root, "a.rar");
        RarBuilder.Write(path, ("docs/ünï.txt", Text("hello")), ("empty.txt", []));
        using SevenZipArchive archive = Library.Open(path);

        Assert.Equal("Rar5", archive.Format.Name);
        Assert.False(archive.CanEdit);
        Assert.False(archive.HasErrors);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal(["docs/ünï.txt", "empty.txt"], OutputFiles());
        Assert.Equal("hello", File.ReadAllText(Path.Combine(Output, "docs", "ünï.txt")));
    }

    [Fact]
    public void Reports_damaged_data()
    {
        string path = Path.Combine(Root, "a.rar");
        RarBuilder.Write(path, ("a.txt", Text("find me")));
        byte[] bytes = File.ReadAllBytes(path);
        bytes[bytes.AsSpan().IndexOf("find me"u8)]++;
        File.WriteAllBytes(path, bytes);

        using SevenZipArchive archive = Library.Open(path);
        Assert.Equal(EntryStatus.CrcError, Assert.Single(archive.Test().Issues).Status);
    }

    [Theory]
    [InlineData("a.part1.rar")]
    [InlineData("a.part3.rar")]
    public void Opens_all_parts_from_any_of_them(string opened)
    {
        string[] parts = CreateParts("a.part1.rar", "a.part2.rar", "a.part3.rar");
        using SevenZipArchive archive = Library.Open(Path.Combine(Root, opened));

        Assert.Equal(parts[0], archive.FilePath);
        Assert.Equal(Content.Length, Assert.Single(archive.Entries).Size);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal(Content, File.ReadAllBytes(Path.Combine(Output, "docs", "big.bin")));
    }

    [Fact]
    public void A_missing_part_is_reported_and_leaves_no_file()
    {
        string[] parts = CreateParts("a.part1.rar", "a.part2.rar", "a.part3.rar");
        File.Delete(parts[2]);
        using SevenZipArchive archive = Library.Open(parts[0]);
        Assert.False(archive.Extract(Output).IsSuccess);
        Assert.Empty(OutputFiles());
    }

    [Fact]
    public void Closing_releases_every_part()
    {
        string[] parts = CreateParts("a.part1.rar", "a.part2.rar");
        Library.Open(parts[0]).Dispose();
        foreach (string part in parts)
        {
            using FileStream stream = new(part, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
    }

    [Fact]
    public void Joins_a_file_that_was_cut_into_numbered_parts()
    {
        File.WriteAllBytes(Path.Combine(Root, "a.bin.001"), Content[..6_000]);
        File.WriteAllBytes(Path.Combine(Root, "a.bin.002"), Content[6_000..]);
        using SevenZipArchive archive = Library.Open(Path.Combine(Root, "a.bin.002"));

        Assert.Equal("a.bin", Assert.Single(archive.Entries).Path);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal(Content, File.ReadAllBytes(Path.Combine(Output, "a.bin")));
    }
}