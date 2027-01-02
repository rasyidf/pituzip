using System.Formats.Tar;
using System.Text;

namespace PituZip.Engine.Tests;

/// <summary>Looking for text in the files of an archive.</summary>
public sealed class TextSearchTests : ArchiveTestBase
{
    private static byte[] Bytes(string text, Encoding encoding) => [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];

    private string Create(string format, string? password, params (string Path, byte[] Content)[] items)
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "src")).FullName;
        foreach ((string path, byte[] content) in items)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }

        string archive = Path.Combine(Root, "a." + format);
        Library.Create(archive, SourceScan.Run(Directory.GetFileSystemEntries(folder).Order()).Items,
            new CreateOptions(Library.Formats.Single(f => f.Name == format)) { Password = password });
        return archive;
    }

    private static TextSearchResult Search(string path, string text, bool matchCase = false, string? password = null)
    {
        using SevenZipArchive archive = Library.Open(path);
        archive.Password = password;
        return TextSearch.Run(archive, archive.Entries, text, matchCase);
    }

    private static string[] Names(TextSearchResult result) => [.. result.Found.Select(e => e.Path.Replace('\\', '/')).Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData("zip", null)]
    [InlineData("7z", null)]
    [InlineData("tar", null)]
    [InlineData("zip", "secret")]
    [InlineData("7z", "secret")]
    public void Finds_the_same_as_unpacking_and_looking(string format, string? password)
    {
        var random = new Random(3);
        string[] words = ["alpha", "Beta", "gamma", "Ünïcode", "文字", "needle", "NEEDLE", "need", "le", "\n"];
        (string Path, byte[] Content)[] items = [.. Enumerable.Range(0, 60).Select(i =>
        {
            string text = string.Join(' ', random.GetItems(words, random.Next(0, 30)));
            return ($"d{i % 3}/f{i}.txt", Bytes(text, (i % 4) switch { 0 => Encoding.Unicode, 1 => Encoding.BigEndianUnicode, 2 => Encoding.UTF8, _ => new UTF8Encoding(false) }));
        })];
        string path = Create(format, password, items);
        foreach (string wanted in new[] { "needle", "ünÏcode", "文字", "a b", "need le" })
        {
            foreach (bool matchCase in new[] { false, true })
            {
                StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                string[] expected = [.. items.Where(i => File.ReadAllText(Path.Combine(Root, "src", i.Path)).Contains(wanted, comparison)).Select(i => i.Path).Order(StringComparer.Ordinal)];
                TextSearchResult result = Search(path, wanted, matchCase, password);
                Assert.Equal(expected, Names(result));
                Assert.Equal(0, result.NotText);
                Assert.True(result.Summary.IsSuccess);
            }
        }
    }

    [Theory]
    [InlineData(7998)]
    [InlineData(32765)]
    [InlineData(65534)]
    [InlineData(99990)]
    public void Finds_text_across_the_pieces_it_is_read_in(int start)
    {
        foreach (Encoding encoding in new Encoding[] { Encoding.UTF8, Encoding.Unicode })
        {
            byte[] content = Bytes(new string('x', start) + "nädel" + new string('y', 50_000), encoding);
            Assert.Single(Search(CreateZip($"{start}{encoding.CodePage}.zip", ("a.txt", content)), "nädel").Found);
            Assert.Empty(Search(CreateZip($"{start}{encoding.CodePage}n.zip", ("a.txt", content)), "nädels").Found);
        }
    }

    [Fact]
    public void Leaves_out_what_is_not_text()
    {
        byte[] program = [0x7F, 0x45, 0x4C, 0x46, 0, 0, 0, 1, .. Text("needle"), 0, 1, 2, 3, 0, 0];
        string path = CreateZip("a.zip", ("program", program), ("empty", []), ("short", Text("n")), ("yes", Text("a needle")),
            ("utf16-without-mark", new UnicodeEncoding(false, false).GetBytes("one needle")));
        TextSearchResult result = Search(path, "needle");
        Assert.Equal(["utf16-without-mark", "yes"], Names(result));
        Assert.Equal(1, result.NotText);
    }

    [Fact]
    public void Does_not_follow_links()
    {
        string path = CreateTar("a.tar",
            new PaxTarEntry(TarEntryType.RegularFile, "a") { DataStream = new MemoryStream(Text("needle")) },
            new PaxTarEntry(TarEntryType.SymbolicLink, "needle") { LinkName = "needle" });
        Assert.Equal(["a"], Names(Search(path, "needle")));
    }

    [Fact]
    public void Damaged_files_are_listed_and_not_found()
    {
        string path = CreateZip("a.zip", ("good", Text("needle one")), ("bad", Text("needle two" + string.Concat(new Random(1).GetItems("0123456789abcdef".ToCharArray(), 4000)))));
        byte[] bytes = File.ReadAllBytes(path);
        bytes[bytes.AsSpan().LastIndexOf("PK\x03\x04"u8) + 1000] ^= 1;
        File.WriteAllBytes(path, bytes);
        TextSearchResult result = Search(path, "needle");
        Assert.Equal(["good"], Names(result));
        Assert.Equal("bad", Assert.Single(result.Summary.Issues).Path);
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void Stops_when_told_to()
    {
        using SevenZipArchive archive = Library.Open(CreateZip("a.zip", ("a", Text("a"))));
        Assert.Throws<OperationCanceledException>(() => TextSearch.Run(archive, archive.Entries, "a", false, null, new CancellationToken(true)));
        Assert.Throws<ArgumentException>(() => TextSearch.Run(archive, archive.Entries, "", false));
    }
}