namespace SevenZip.Engine.Tests;

/// <summary>Helpers for tests that write archives.</summary>
public abstract class WriteTestBase : ArchiveTestBase
{
    protected string Source => Path.Combine(Root, "src");

    protected string Archive(string format) => Path.Combine(Root, "new." + format);

    protected static ArchiveFormat Format(string name) => Library.Formats.Single(f => f.Name == name);

    protected string WriteSource(string name, string content)
    {
        string path = Path.Combine(Source, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>Creates src/ with nested, empty and Unicode content and packs it.</summary>
    protected string CreateSample(string format, string? password = null, bool encryptNames = false)
    {
        WriteSource("a.txt", "alpha");
        WriteSource("sub/b.txt", "beta");
        WriteSource("sub/ünï-文-😀.txt", "unicode");
        WriteSource("empty.txt", "");
        Directory.CreateDirectory(Path.Combine(Source, "empty-dir"));
        OperationSummary summary = Library.Create(Archive(format), SourceScan.Run([Source]).Items,
            new CreateOptions(Format(format)) { Password = password, EncryptNames = encryptNames });
        Assert.True(summary.IsSuccess);
        return Archive(format);
    }

    protected static string[] Paths(SevenZipArchive archive) =>
        [.. archive.Entries.Select(e => e.Path.Replace('\\', '/')).Order(StringComparer.Ordinal)];

    protected static ArchiveEntry Find(SevenZipArchive archive, string path) =>
        archive.Entries.Single(e => e.Path.Replace('\\', '/') == path);

    protected string ReadOutput(string name) => File.ReadAllText(Path.Combine(Output, name));

    protected void AssertNoLeftovers() =>
        Assert.DoesNotContain(Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories), f => f.Contains(".7zpart"));
}