using System.IO.Compression;
using System.Security.Cryptography;

namespace PituZip.Engine.Tests;

/// <summary>Volumes, single-file formats, and the less common compression settings.</summary>
public sealed class AdvancedCreateTests : WriteTestBase
{
    private static readonly byte[] Noise = CreateNoise(300_000);

    private static byte[] CreateNoise(int size)
    {
        var data = new byte[size];
        new Random(7).NextBytes(data);
        return data;
    }

    private OperationSummary Create(string path, CreateOptions options, bool overwrite = false) =>
        Library.Create(path, SourceScan.Run([Source]).Items, options, overwrite);

    private string WriteNoise(string name = "noise.bin")
    {
        string path = WriteSource(name, "");
        File.WriteAllBytes(path, Noise);
        return path;
    }

    [Theory]
    [InlineData("7z", null)]
    [InlineData("7z", Password)]
    [InlineData("zip", Password)]
    [InlineData("tar", null)]
    public void Volumes_are_written_and_read_as_one_archive(string format, string? password)
    {
        WriteNoise();
        WriteSource("a.txt", "alpha");
        string path = Archive(format);
        var options = new CreateOptions(Format(format)) { VolumeBytes = 100_000, Password = password, EncryptNames = password is not null };
        Assert.True(Create(path, options).IsSuccess);

        Assert.False(File.Exists(path));
        IReadOnlyList<string> parts = SplitFile.FindParts(path);
        Assert.Equal(4, parts.Count);
        Assert.All(parts.Take(3), p => Assert.Equal(100_000, new FileInfo(p).Length));
        AssertNoLeftovers();

        using SevenZipArchive archive = Library.Open(parts[2], password);
        Assert.Equal(format, archive.Format.Name);
        Assert.False(archive.CanEdit);
        Assert.False(archive.HasErrors);
        Assert.Equal(parts.Sum(p => new FileInfo(p).Length), archive.FileSize);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal(Noise, File.ReadAllBytes(Path.Combine(Output, "src/noise.bin")));
    }

    [Fact]
    public void A_shorter_set_of_volumes_replaces_a_longer_one_completely()
    {
        string noise = WriteNoise();
        string path = Archive("7z");
        Create(path, new CreateOptions(Format("7z")) { VolumeBytes = 50_000 });
        Assert.True(SplitFile.FindParts(path).Count > 5);
        Assert.Throws<IOException>(() => Create(path, new CreateOptions(Format("7z")) { VolumeBytes = 50_000 }));

        File.WriteAllText(noise, "short");
        Create(path, new CreateOptions(Format("7z")) { VolumeBytes = 50_000 }, overwrite: true);
        Assert.Single(SplitFile.FindParts(path));
        using SevenZipArchive archive = Library.Open(SplitFile.PartPath(path, 1));
        Assert.True(archive.Test().IsSuccess);
    }

    [Fact]
    public void Leftover_parts_of_another_set_are_not_replaced_without_permission()
    {
        WriteNoise();
        string path = Archive("7z");
        File.WriteAllText(SplitFile.PartPath(path, 2), "precious");
        Assert.Throws<IOException>(() => Create(path, new CreateOptions(Format("7z")) { VolumeBytes = 100_000 }));
        Assert.Equal("precious", File.ReadAllText(SplitFile.PartPath(path, 2)));
        Assert.False(File.Exists(SplitFile.PartPath(path, 1)));
        AssertNoLeftovers();
    }

    [Fact]
    public void Split_file_handles_seeking_and_resizing()
    {
        string path = Path.Combine(Root, "x");
        using (var split = SplitFile.Create(path, 10))
        {
            split.Write(Text("0123456789abcdefghijKLMNO"));
            split.Position = 8;
            split.Write(Text("##"));
            split.SetLength(22);
            split.Position = 28;
            split.Write(Text("!"));
            Assert.Equal(29, split.Length);
        }

        Assert.Equal([10, 10, 9], SplitFile.FindParts(path).Select(p => new FileInfo(p).Length));
        using var read = SplitFile.OpenRead(SplitFile.FindParts(path));
        using var copy = new MemoryStream();
        read.CopyTo(copy);
        Assert.Equal(Text("01234567##abcdefghijKL\0\0\0\0\0\0!"), copy.ToArray());
        Assert.True(SplitFile.IsPartOf(path + ".1000", path));
        Assert.False(SplitFile.IsPartOf(path + ".txt", path));
        Assert.False(SplitFile.IsPartOf(path + "y.001", path));
    }

    [Theory]
    [InlineData("gzip", "gz")]
    [InlineData("bzip2", "bz2")]
    [InlineData("xz", "xz")]
    public void Single_file_formats_hold_one_file(string format, string extension)
    {
        string file = WriteSource("a.txt", new string('a', 10_000));
        string path = Path.Combine(Root, "a.txt." + extension);
        var options = new CreateOptions(Format(format)) { Strength = CompressionStrength.Ultra };
        Assert.True(Library.Create(path, SourceScan.Run([file]).Items, options).IsSuccess);
        using (SevenZipArchive archive = Library.Open(path))
        {
            Assert.Equal(format, archive.Format.Name);
            Assert.True(archive.Extract(Output).IsSuccess);
        }

        Assert.Equal(new string('a', 10_000), ReadOutput("a.txt"));
        Assert.Throws<SevenZipException>(() => Create(Path.Combine(Root, "b." + extension), new CreateOptions(Format(format))));
        Assert.Throws<SevenZipException>(() => Library.Create(Path.Combine(Root, "c"), SourceScan.Run([file]).Items, options with { Password = "x" }));
        AssertNoLeftovers();
    }

    [Fact]
    public void Gzip_is_read_by_other_programs()
    {
        string file = WriteSource("a.txt", "alpha");
        string path = Path.Combine(Root, "a.gz");
        Library.Create(path, SourceScan.Run([file]).Items, new CreateOptions(Format("gzip")));
        using var reader = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        Assert.Equal("alpha", reader.ReadToEnd());
    }

    [Fact]
    public void Wim_holds_folders()
    {
        string path = CreateSample("wim");
        using SevenZipArchive archive = Library.Open(path);
        Assert.False(archive.CanEdit);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal("beta", ReadOutput("src/sub/b.txt"));
        Assert.True(Directory.Exists(Path.Combine(Output, "src/empty-dir")));
    }

    [Theory]
    [InlineData("7z", CompressionMethod.Automatic, 8)]
    [InlineData("7z", CompressionMethod.Lzma, 8)]
    [InlineData("7z", CompressionMethod.Ppmd, 32)]
    [InlineData("zip", CompressionMethod.Automatic, 8)]
    [InlineData("zip", CompressionMethod.Deflate64, 8)]
    [InlineData("zip", CompressionMethod.Lzma, 8)]
    [InlineData("xz", CompressionMethod.Automatic, 8)]
    [InlineData("gzip", CompressionMethod.Automatic, 8)]
    public void Word_size_changes_the_result(string format, CompressionMethod method, int wordSize)
    {
        var random = new Random(3);
        string[] words = [.. Enumerable.Range(0, 400).Select(_ => random.Next(1_000_000).ToString("x"))];
        string file = WriteSource("a.txt", string.Join(' ', Enumerable.Range(0, 40_000).Select(_ => words[random.Next(words.Length)])));
        byte[] Pack(string name, int? size)
        {
            string path = Path.Combine(Root, name);
            Library.Create(path, SourceScan.Run([file]).Items, new CreateOptions(Format(format)) { Method = method, WordSize = size, Threads = 1 });
            using SevenZipArchive archive = Library.Open(path);
            Assert.True(archive.Test().IsSuccess);
            return SHA256.HashData(File.ReadAllBytes(path));
        }

        Assert.NotEqual(Pack("default", null), Pack("changed", wordSize));
    }

    [Fact]
    public void Solid_block_size_limits_what_is_packed_together()
    {
        WriteSource("a.txt", new string('a', 700_000));
        WriteSource("b.txt", new string('b', 700_000));
        int Blocks(string name, int? megabytes)
        {
            string path = Path.Combine(Root, name);
            Create(path, new CreateOptions(Format("7z")) { SolidBlockMegabytes = megabytes });
            using SevenZipArchive archive = Library.Open(path);
            return archive.Entries.Count(e => e.PackedSize > 0);
        }

        Assert.Equal(1, Blocks("one.7z", null));
        Assert.Equal(2, Blocks("two.7z", 1));
    }

    [Fact]
    public void Sorting_by_type_puts_similar_files_together()
    {
        WriteSource("a.txt", "alpha");
        WriteSource("b.html", "beta");
        WriteSource("c.txt", "gamma");
        string[] Order(string name, CreateOptions options)
        {
            string path = Path.Combine(Root, name);
            Create(path, options);
            using SevenZipArchive archive = Library.Open(path);
            Assert.True(archive.Test().IsSuccess);
            return [.. archive.Entries.Where(e => !e.IsDirectory).Select(e => Path.GetExtension(e.Path))];
        }

        var options = new CreateOptions(Format("7z"));
        Assert.Equal([".txt", ".html", ".txt"], Order("plain.7z", options));
        string[] sorted = Order("sorted.7z", options with { SortByType = true });
        Assert.Equal(1, Math.Abs(Array.IndexOf(sorted, ".txt") - Array.LastIndexOf(sorted, ".txt")));

        // Not solid, or a format that never is: the choice has no effect.
        Assert.Equal([".txt", ".html", ".txt"], Order("single.7z", options with { SortByType = true, Solid = false }));
        Assert.Equal([".txt", ".html", ".txt"], Order("x.zip", new CreateOptions(Format("zip")) { SortByType = true }));
    }

    [Fact]
    public void Zip_can_use_the_old_encryption()
    {
        WriteSource("a.txt", "alpha");
        string path = Archive("zip");
        Create(path, new CreateOptions(Format("zip")) { Password = Password, Encryption = "ZipCrypto" });
        using SevenZipArchive archive = Library.Open(path, Password);
        Assert.Contains("ZipCrypto", Find(archive, "src/a.txt").Method);
        Assert.True(archive.Test().IsSuccess);
    }

    [Theory]
    [InlineData("7z", "ZipCrypto")]
    [InlineData("zip", "aes128")]
    public void Encryption_the_format_does_not_have_is_refused(string format, string encryption)
    {
        string file = WriteSource("a.txt", "alpha");
        var options = new CreateOptions(Format(format)) { Password = Password, Encryption = encryption };
        SevenZipException error = Assert.Throws<SevenZipException>(
            () => Library.Create(Archive(format), SourceScan.Run([file]).Items, options));
        Assert.Equal($"{format} archives do not have '{encryption}' encryption.", error.Message);
        Assert.False(File.Exists(Archive(format)));

        // Without a password nothing is encrypted, so the id does not matter.
        Library.Create(Archive(format), SourceScan.Run([file]).Items, options with { Password = null });
        AssertNoLeftovers();
    }

    [Fact]
    public void Every_profile_names_a_format_the_library_can_create()
    {
        Assert.Equal(FormatProfile.All.Count, FormatProfile.All.Select(p => p.EngineName).Distinct().Count());
        Assert.All(FormatProfile.All, profile =>
        {
            ArchiveFormat format = Format(profile.EngineName);
            Assert.True(format.CanCreate);
            Assert.Same(profile, format.Profile);
            Assert.Equal(CompressionMethod.Automatic, profile.Methods[0]);
            Assert.Equal(profile.Encryptions.Count > 0, profile.EncryptionProperty is not null);
        });
        Assert.Null(FormatProfile.Find("rar"));
    }

    [Fact]
    public void Parameters_are_passed_on_and_wrong_ones_refused()
    {
        WriteSource("a.txt", "alpha");
        Create(Archive("7z"), new CreateOptions(Format("7z")) { Parameters = "0=PPMd  mt=1 hc-" });
        using (SevenZipArchive archive = Library.Open(Archive("7z")))
        {
            Assert.StartsWith("PPMD", Find(archive, "src/a.txt").Method);
        }

        Assert.NotNull(CreateOptions.CheckParameters("=5"));
        Assert.Null(CreateOptions.CheckParameters("  "));
        Assert.Throws<SevenZipException>(() => Create(Path.Combine(Root, "x.7z"), new CreateOptions(Format("7z")) { Parameters = "nonsense=1" }));
        AssertNoLeftovers();
    }

    [Fact]
    public void Memory_estimate_grows_with_the_dictionary()
    {
        var settings = new CompressionSettings { Threads = 2 };
        FormatProfile sevenZip = FormatProfile.Find("7z")!;
        MemoryEstimate normal = MemoryEstimate.For(sevenZip, settings)!;
        Assert.InRange(normal.Extract >> 20, 33, 35);
        Assert.InRange(normal.Compress >> 20, 300, 420);
        Assert.True(MemoryEstimate.For(sevenZip, settings with { DictionaryMegabytes = 256 })!.Compress > normal.Compress * 6);
        Assert.InRange(MemoryEstimate.For(sevenZip, settings with { Threads = 14 })!.Compress >> 20, 2200, 2800);
        Assert.Null(MemoryEstimate.For(FormatProfile.Find("zip")!, settings));
        Assert.Null(MemoryEstimate.For(sevenZip, settings with { Strength = CompressionStrength.Store }));
    }

    [Theory]
    [InlineData("7z", CompressionMethod.Automatic, CompressionStrength.Normal, 4, true)]
    [InlineData("7z", CompressionMethod.Lzma2, CompressionStrength.Normal, 4, true)]
    [InlineData("7z", CompressionMethod.Automatic, CompressionStrength.Normal, 2, false)]
    [InlineData("7z", CompressionMethod.Automatic, CompressionStrength.Maximum, 4, false)]
    [InlineData("xz", CompressionMethod.Automatic, CompressionStrength.Normal, 4, true)]
    [InlineData("xz", CompressionMethod.Automatic, CompressionStrength.Maximum, 4, false)]
    public void Normal_is_cut_into_blocks_for_more_cores(string format, CompressionMethod method, CompressionStrength strength, int threads, bool isCut)
    {
        // The same noise before and after the end of the first block, which only a larger block can use. The rest are zeros.
        var content = new byte[34 << 20];
        new Random(1).NextBytes(content.AsSpan(30 << 20, 1 << 20));
        content.AsSpan(30 << 20, 1 << 20).CopyTo(content.AsSpan(33 << 20));
        string source = Path.Combine(Root, "large.bin");
        File.WriteAllBytes(source, content);
        long Size(string parameters)
        {
            string path = Path.Combine(Root, "x." + format);
            Library.Create(path, SourceScan.Run([source]).Items, new CreateOptions(Library.Formats.Single(f => f.Name == format))
            {
                Method = method,
                Strength = strength,
                Threads = threads,
                Parameters = parameters,
            }, overwrite: true);
            using SevenZipArchive archive = Library.Open(path);
            Assert.True(archive.Test().IsSuccess);
            return new FileInfo(path).Length;
        }

        // Parameters win over the app's choice.
        long whole = Size("c=128m");
        Assert.InRange(whole, 1 << 20, 11 << 17);
        Assert.InRange((double)Size(string.Empty) / whole, isCut ? 1.9 : 1, isCut ? 2.1 : 1.001);
    }
}