using System.Formats.Tar;
using System.Security.Cryptography;

namespace PituZip.Engine.Tests;

/// <summary>Archives that are no files on disk, such as those from a link.</summary>
public sealed class StreamTests : WriteTestBase
{
    private const string Lost = "The connection was lost.";

    private string Create(string kind)
    {
        string path = Path.Combine(Root, "new." + kind);
        switch (kind)
        {
            case "rar":
                RarBuilder.Write(path, ("docs/ünï.txt", Text("hello")), ("empty.txt", []), ("big.bin", RandomNumberGenerator.GetBytes(200_000)));
                return path;
            case "tar":
                return CreateTar("new.tar", new PaxTarEntry(TarEntryType.Directory, "d"),
                    new PaxTarEntry(TarEntryType.RegularFile, "d/ünï") { DataStream = new MemoryStream(Text("x")) },
                    new PaxTarEntry(TarEntryType.SymbolicLink, "link") { LinkName = "d/ünï" });
            case "gz":
                string source = WriteSource("one.txt", "one");
                Library.Create(path, SourceScan.Run([source]).Items, new CreateOptions(Format("gzip")));
                return path;
            default:
                return CreateSample(kind);
        }
    }

    private static SevenZipArchive OpenStream(string path, string? password = null, bool isDownloaded = false) =>
        Library.Open(File.OpenRead(path), Path.GetFileName(path), isDownloaded, password);

    private Dictionary<string, string> ExtractTo(SevenZipArchive archive, string folder)
    {
        string target = Path.Combine(Root, folder);
        Assert.True(archive.Extract(target).IsSuccess);

        // The rar files of these tests have no times.
        bool hasTimes = archive.Entries.All(e => e.ModifiedUtc is not null);
        return Directory.EnumerateFileSystemEntries(target, "*", SearchOption.AllDirectories).ToDictionary(
            p => Path.GetRelativePath(target, p),
            p => File.Exists(p) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))) + (hasTimes ? File.GetLastWriteTimeUtc(p).Ticks : null) : "folder");
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("7z")]
    [InlineData("rar")]
    [InlineData("tar")]
    [InlineData("gz")]
    [InlineData("wim")]
    public void A_stream_gives_the_same_as_the_file(string kind)
    {
        string path = Create(kind);
        using SevenZipArchive file = Library.Open(path);
        using SevenZipArchive stream = OpenStream(path);

        Assert.Equal(file.Entries, stream.Entries);
        Assert.Equal((file.Format, file.FileSize, file.Comment, file.HasErrors, file.IsSolid),
            (stream.Format, stream.FileSize, stream.Comment, stream.HasErrors, stream.IsSolid));
        Assert.Equal(ExtractTo(file, "from-file"), ExtractTo(stream, "from-stream"));
        Assert.True(stream.Test().IsSuccess);
    }

    [Theory]
    [InlineData("plain.7z")]
    [InlineData("encrypted.7z")]
    [InlineData("encrypted-names.7z")]
    [InlineData("encrypted.zip")]
    public void The_fixtures_give_the_same_from_a_stream(string name)
    {
        using SevenZipArchive file = Library.Open(Fixture(name), Password);
        using SevenZipArchive stream = OpenStream(Fixture(name), Password);
        Assert.Equal(file.Entries, stream.Entries);
        Assert.Equal(ExtractTo(file, "from-file"), ExtractTo(stream, "from-stream"));
    }

    [Fact]
    public void Many_files_of_a_zip_are_read_by_one_thread()
    {
        string path = CreateZip("many.zip", [.. Enumerable.Range(0, 40).Select(i => ($"{i}.bin", RandomNumberGenerator.GetBytes(200_000)))]);
        var source = new TestStream(File.OpenRead(path));
        using (SevenZipArchive stream = Library.Open(source, "many.zip", isDownloaded: false))
        {
            Assert.True(stream.Extract(Output).IsSuccess);
            Assert.Equal(40, OutputFiles().Length);
        }

        Assert.False(source.WasShared);
        Assert.True(source.IsClosed);
    }

    [Fact]
    public void It_cannot_be_changed_and_has_no_path()
    {
        using SevenZipArchive archive = OpenStream(CreateSample("7z"));
        Assert.True(archive.IsStream);
        Assert.Equal("new.7z", archive.FilePath);
        Assert.Empty(archive.FilePaths);
        Assert.False(archive.CanEdit);
        Assert.False(archive.CanSetComment);
        Assert.Throws<SevenZipException>(() => archive.Update(new ArchiveEdit { Delete = [archive.Entries[0]] }));
        Assert.Throws<SevenZipException>(() => archive.SetComment("x"));
    }

    [Fact]
    public void Parts_beside_the_program_are_not_looked_for()
    {
        string[] parts = [Path.Combine(Root, "a.part1.rar"), Path.Combine(Root, "a.part2.rar")];
        RarBuilder.WriteParts(parts, "big.bin", RandomNumberGenerator.GetBytes(10_000));
        using SevenZipArchive archive = Library.Open(File.OpenRead(parts[0]), parts[0], isDownloaded: false);
        Assert.Empty(archive.FilePaths);
        Assert.False(archive.Extract(Output).IsSuccess);
        Assert.Empty(OutputFiles());
    }

    [Fact]
    public void The_stream_stays_open_until_opening_works()
    {
        var source = new TestStream(File.OpenRead(Fixture("encrypted-names.7z")));
        Assert.False(Assert.Throws<ArchivePasswordException>(() => Library.Open(source, "a.7z", isDownloaded: false)).WasProvided);
        Assert.True(Assert.Throws<ArchivePasswordException>(() => Library.Open(source, "a.7z", isDownloaded: false, "wrong")).WasProvided);
        Assert.False(source.IsClosed);
        Library.Open(source, "a.7z", isDownloaded: false, Password).Dispose();
        Assert.True(source.IsClosed);

        using var text = new MemoryStream(Text("no archive"));
        Assert.Throws<UnsupportedArchiveException>(() => Library.Open(text, "a.txt", isDownloaded: false));
        Assert.True(text.CanRead);
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("7z")]
    [InlineData("rar")]
    [InlineData("tar")]
    public void The_real_reason_shows_when_reading_fails(string kind)
    {
        string path = Create(kind);
        int reads;
        using (var counter = new TestStream(File.OpenRead(path)))
        using (SevenZipArchive archive = Library.Open(counter, "a." + kind, isDownloaded: false))
        {
            reads = counter.Reads;
        }

        // At every read while opening. It must never look like a damaged archive, or like none.
        for (int i = 0; i < reads; i++)
        {
            using var source = new TestStream(File.OpenRead(path)) { FailAfter = i };
            Assert.Equal(Lost, Assert.Throws<IOException>(() => Library.Open(source, "a." + kind, isDownloaded: false)).Message);
        }

        var later = new TestStream(File.OpenRead(path));
        using SevenZipArchive open = Library.Open(later, "a." + kind, isDownloaded: false);
        later.FailAfter = later.Reads;
        Assert.Equal(Lost, Assert.Throws<IOException>(() => open.Extract(Output)).Message);
        AssertNoLeftovers();

        // The connection is back. Empty files need no data, so they can be there already.
        later.FailAfter = int.MaxValue;
        Assert.True(open.Extract(Output, overwrite: OverwriteMode.Overwrite).IsSuccess);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_7z_file_says_if_it_is_solid_before_anything_is_read(bool isSolid)
    {
        for (int i = 0; i < 4; i++)
        {
            WriteSource($"{i}.txt", new string((char)('a' + i), 50_000));
        }

        Library.Create(Archive("7z"), SourceScan.Run([Source]).Items,
            new CreateOptions(Format("7z"), new CompressionSettings { Parameters = isSolid ? "s=on" : "s=off" }));
        using SevenZipArchive archive = OpenStream(Archive("7z"));
        Assert.Equal(isSolid, archive.IsSolid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_rar_file_says_if_it_is_solid(bool isSolid)
    {
        string path = Path.Combine(Root, "a.rar");
        RarBuilder.WriteClaim(path, 1 | (3 << 7), isSolid);
        using SevenZipArchive archive = OpenStream(path);
        Assert.Equal(isSolid, archive.IsSolid);
    }

    [DownloadMarkTests.MarkFact]
    public void Files_from_a_download_are_marked_without_the_address()
    {
        string path = CreateZip("a.zip", ("d/a", Text("x")));
        using (SevenZipArchive archive = OpenStream(path, isDownloaded: true))
        {
            archive.Extract(Output);
        }

        string mark = DownloadMark.Read(Path.Combine(Output, "d", "a"))!;
        Assert.Matches(OperatingSystem.IsWindows() ? @"^\[ZoneTransfer\]\r\nZoneId=3\r\n$" : "^0081;[0-9a-f]{8};PituZip;$", mark);

        Assert.Null(DownloadMark.Read(path));
        DownloadMark.Add(path);
        Assert.NotNull(DownloadMark.Read(path));
    }

    [Fact]
    public void Other_streams_leave_no_mark()
    {
        using SevenZipArchive archive = OpenStream(CreateZip("a.zip", ("a", Text("x"))));
        archive.Extract(Output);
        Assert.Null(DownloadMark.Read(Path.Combine(Output, "a")));
    }

    /// <summary>Counts reads, and fails like a lost connection after some of them.</summary>
    private sealed class TestStream(Stream inner) : Stream
    {
        private int _users;

        public int Reads { get; private set; }

        public int FailAfter { get; set; } = int.MaxValue;

        public bool IsClosed { get; private set; }

        /// <summary>True if two threads read at once.</summary>
        public bool WasShared { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override int Read(Span<byte> buffer)
        {
            WasShared |= Interlocked.Increment(ref _users) > 1;
            try
            {
                return Reads++ >= FailAfter ? throw new IOException(Lost) : inner.Read(buffer);
            }
            finally
            {
                Interlocked.Decrement(ref _users);
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void Flush() { }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsClosed = true;
            inner.Dispose();
            base.Dispose(disposing);
        }
    }
}