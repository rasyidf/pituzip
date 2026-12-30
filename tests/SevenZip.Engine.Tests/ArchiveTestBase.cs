using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace SevenZip.Engine.Tests;

/// <summary>Gives each test a temporary folder and the shared engine.</summary>
public abstract class ArchiveTestBase : IDisposable
{
    /// <summary>Password of the encrypted fixtures.</summary>
    protected const string Password = "test-password";

    protected static readonly SevenZipLibrary Library = SevenZipLibrary.Load();

    protected string Root { get; } = Directory.CreateTempSubdirectory("sevenzip-tests-").FullName;

    protected string Output => Path.Combine(Root, "out");

    protected static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    protected string CreateZip(string name, params (string Path, byte[] Content)[] items)
    {
        string path = Path.Combine(Root, name);
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach ((string itemPath, byte[] content) in items)
        {
            using Stream stream = zip.CreateEntry(itemPath).Open();
            stream.Write(content);
        }

        return path;
    }

    protected string CreateTar(string name, params TarEntry[] entries)
    {
        string path = Path.Combine(Root, name);
        using var writer = new TarWriter(File.Create(path));
        foreach (TarEntry entry in entries)
        {
            writer.WriteEntry(entry);
        }

        return path;
    }

    protected static byte[] Text(string value) => Encoding.UTF8.GetBytes(value);

    protected string[] OutputFiles() => Directory.Exists(Output)
        ? [.. Directory.EnumerateFiles(Output, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Output, f).Replace('\\', '/')).Order(StringComparer.Ordinal)]
        : [];

    public void Dispose()
    {
        Directory.Delete(Root, recursive: true);
        GC.SuppressFinalize(this);
    }
}