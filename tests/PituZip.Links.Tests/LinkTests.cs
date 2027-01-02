using System.IO.Compression;
using System.Security.Cryptography;

using PituZip.Engine;

namespace PituZip.Links.Tests;

/// <summary>Reads from a server on this computer that is slow, cuts off, ignores ranges or changes the file.</summary>
public sealed class LinkTests : IDisposable
{
    private static readonly SevenZipLibrary Library = SevenZipLibrary.Load();

    private static readonly LinkOptions Quick = new()
    {
        Patience = TimeSpan.FromMilliseconds(500),
        Pauses = [TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(5)],
    };

    private readonly string _root = Directory.CreateTempSubdirectory("pituzip-links-tests-").FullName;

    private string Output => Path.Combine(_root, "out");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static byte[] Random(int size)
    {
        var data = new byte[size];
        new Random(7).NextBytes(data);
        return data;
    }

    /// <summary>Makes an archive with files that cannot be compressed, and remembers what they have to be.</summary>
    private (byte[] Archive, Dictionary<string, string> Hashes) Create(string format, int files = 20, int size = 300_000, bool isSolid = false)
    {
        string folder = Directory.CreateDirectory(Path.Combine(_root, "src")).FullName;
        var hashes = new Dictionary<string, string>();
        for (int i = 0; i < files; i++)
        {
            byte[] data = RandomNumberGenerator.GetBytes(size + i);
            File.WriteAllBytes(Path.Combine(folder, $"{i}.bin"), data);
            hashes.Add($"{i}.bin", Convert.ToHexString(SHA256.HashData(data)));
        }

        string path = Path.Combine(_root, "new." + format);
        Library.Create(path, SourceScan.Run(Directory.GetFiles(folder)).Items,
            new CreateOptions(Library.Formats.Single(f => f.Name == format), new CompressionSettings { Parameters = format == "7z" ? isSolid ? "s=on" : "s=off" : "" }));
        return (File.ReadAllBytes(path), hashes);
    }

    private Dictionary<string, string> Extracted() => Directory.GetFiles(Output)
        .ToDictionary(f => Path.GetFileName(f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));

    private static SevenZipArchive Open(TestServer server, LinkOptions? options = null, string path = "a.zip")
    {
        LinkSource source = LinkSource.Connect(server.Url(path), options ?? Quick);
        return Library.Open(source.OpenStream(), source.Name, isDownloaded: true);
    }

    [Theory]
    [InlineData("zip", false)]
    [InlineData("7z", false)]
    [InlineData("7z", true)]
    [InlineData("tar", false)]
    public void Everything_has_the_right_content(string format, bool isSolid)
    {
        (byte[] archive, Dictionary<string, string> hashes) = Create(format, isSolid: isSolid);
        using var server = new TestServer(archive) { Delay = TimeSpan.FromMilliseconds(2) };
        using SevenZipArchive opened = Open(server);
        Assert.True(opened.Extract(Output).IsSuccess);
        Assert.Equal(hashes, Extracted());
        Assert.NotNull(OperatingSystem.IsLinux() ? "" : DownloadMark.Read(Path.Combine(Output, "1.bin")));

        // Reading ahead must not fetch much twice, and one request for each block would be slow.
        Assert.InRange(server.Sent, 1, archive.Length * 3 / 2);
        Assert.InRange(server.Requests, 1, 45);
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("7z")]
    public void The_list_and_one_file_need_only_a_part(string format)
    {
        (byte[] archive, Dictionary<string, string> hashes) = Create(format, files: 40);
        using var server = new TestServer(archive);
        using SevenZipArchive opened = Open(server);
        Assert.InRange(server.Sent, 1, 512 * 1024);
        opened.Extract(Output, [opened.Entries.Single(e => e.Path == "20.bin")]);
        Assert.Equal(hashes["20.bin"], Extracted()["20.bin"]);
        Assert.InRange(server.Sent, 1, archive.Length / 3);
    }

    [Fact]
    public void Files_that_are_there_are_not_fetched_again()
    {
        (byte[] archive, Dictionary<string, string> hashes) = Create("zip", files: 20, size: 1_000_000);
        using var server = new TestServer(archive);
        using (SevenZipArchive first = Open(server))
        {
            first.Extract(Output, [.. first.Entries.Take(18)]);
        }

        server.Reset();
        using SevenZipArchive second = Open(server);
        second.Extract(Output);
        Assert.Equal(hashes, Extracted());
        Assert.InRange(server.Sent, 1, archive.Length / 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_connection_that_is_cut_goes_on(bool hasRanges)
    {
        byte[] content = Random(3_000_000);
        int cuts = 0;
        using var server = new TestServer(content)
        {
            HasRanges = hasRanges,
            CutAfter = n => n > 1 && cuts++ < 2 ? 400_000 : null,
        };
        LinkSource source = LinkSource.Connect(server.Url("a.bin"), Quick);
        string path = Path.Combine(_root, "a.bin");
        source.Download(path);
        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.InRange(cuts, 2, int.MaxValue);
    }

    [Fact]
    public void Codes_for_a_busy_server_are_tried_again()
    {
        (byte[] archive, Dictionary<string, string> hashes) = Create("zip", files: 3);
        using var server = new TestServer(archive) { Code = (_, n) => n % 2 == 0 ? 503 : null };
        using SevenZipArchive opened = Open(server);
        Assert.True(opened.Extract(Output).IsSuccess);
        Assert.Equal(hashes, Extracted());
    }

    [Fact]
    public void A_long_loss_asks_and_goes_on_where_it_was()
    {
        (byte[] archive, Dictionary<string, string> hashes) = Create("zip");
        using var server = new TestServer(archive);
        bool isDown = false;
        int asked = 0;
        server.Code = (_, _) => isDown ? 503 : null;
        using var stop = new CancellationTokenSource();
        using SevenZipArchive opened = Open(server, Quick with
        {
            Lost = (reason, _) =>
            {
                Assert.Contains("503", reason);
                isDown = ++asked < 2;
                return true;
            },
        });
        isDown = true;
        Assert.True(opened.Extract(Output, cancellationToken: stop.Token).IsSuccess);
        Assert.Equal(2, asked);
        Assert.Equal(hashes, Extracted());
    }

    [Fact]
    public void Giving_up_keeps_only_whole_files()
    {
        (byte[] archive, Dictionary<string, string> hashes) = Create("zip", size: 1_000_000);
        using var server = new TestServer(archive);
        using SevenZipArchive opened = Open(server);
        int before = server.Requests;
        server.Code = (_, n) => n > before + 3 ? 503 : null;
        Assert.Contains("was lost", Assert.Throws<LinkException>(() => opened.Extract(Output)).Message);
        Dictionary<string, string> kept = Extracted();
        Assert.InRange(kept.Count, 1, 19);
        Assert.All(kept, k => Assert.Equal(hashes[k.Key], k.Value));
    }

    [Fact]
    public void A_server_that_falls_silent_is_noticed_and_can_be_stopped()
    {
        (byte[] archive, _) = Create("zip", files: 3);
        using var server = new TestServer(archive);
        using SevenZipArchive opened = Open(server);
        server.IsSilent = true;
        Assert.Contains("in time", Assert.Throws<LinkException>(() => opened.Extract(Output)).Message);

        using SevenZipArchive patient = OpenPatiently(server);
        server.IsSilent = true;
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        long started = Environment.TickCount64;
        Assert.ThrowsAny<OperationCanceledException>(() => patient.Extract(Output, cancellationToken: stop.Token));
        Assert.InRange(Environment.TickCount64 - started, 0, 5000);
    }

    private static SevenZipArchive OpenPatiently(TestServer server)
    {
        server.IsSilent = false;
        return Open(server, new LinkOptions { Patience = TimeSpan.FromMinutes(1) });
    }

    [Theory]
    [InlineData("\"two\"", false)]
    [InlineData("\"one\"", true)]
    [InlineData(null, true)]
    public void A_file_that_changes_is_not_mixed(string? tag, bool isLonger)
    {
        (byte[] archive, _) = Create("zip");
        using var server = new TestServer(archive) { ETag = tag is null ? null : "\"one\"" };
        using SevenZipArchive opened = Open(server);
        server.ETag = tag;
        server.Content = isLonger ? [.. archive, 0] : [.. archive.Reverse()];
        Assert.Contains("changed", Assert.Throws<LinkException>(() => opened.Extract(Output)).Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_ranges_all_of_it_is_fetched(bool saysSize)
    {
        (byte[] archive, _) = Create("zip", files: 3);
        using var server = new TestServer(archive) { HasRanges = false, SaysSize = saysSize };
        LinkSource source = LinkSource.Connect(server.Url("x/a.zip"), Quick);
        Assert.Equal((false, saysSize ? archive.Length : null), (source.HasRanges, source.Size));
        Assert.Throws<InvalidOperationException>(source.OpenStream);

        string path = Path.Combine(_root, "copy.zip");
        source.Download(path);
        Assert.Equal(archive, File.ReadAllBytes(path));
        Assert.NotNull(OperatingSystem.IsLinux() ? "" : DownloadMark.Read(path));
    }

    [Fact]
    public void A_stopped_download_leaves_nothing()
    {
        using var server = new TestServer(Random(5_000_000)) { HasRanges = false };
        LinkSource source = LinkSource.Connect(server.Url("a.zip"), Quick);
        string path = Path.Combine(_root, "copy.zip");
        using var stop = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => source.Download(path, new Stopper(stop), stop.Token));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void An_address_that_runs_out_is_looked_up_again()
    {
        byte[] content = Random(2_000_000);
        int lease = 1;
        using var server = new TestServer(content)
        {
            Redirect = p => p == "a.zip" ? $"signed{lease}.zip" : null,
            Code = (p, _) => p == $"signed{lease}.zip" ? null : 403,
        };
        LinkSource source = LinkSource.Connect(server.Url("a.zip"), Quick);
        using HttpRangeStream stream = source.OpenStream();
        stream.ReadExactly(new byte[100]);
        lease = 2;
        stream.Position = 1_500_000;
        var actual = new byte[1000];
        stream.ReadExactly(actual);
        Assert.Equal(content[1_500_000..1_501_000], actual);
    }

    [Theory]
    [InlineData("a%20b.zip?token=x", null, "a b.zip")]
    [InlineData("get?id=5", "attachment; filename=\"data.7z\"", "data.7z")]
    [InlineData("get", "attachment; filename=\"x.zip\"; filename*=UTF-8''%C3%BCn%C3%AF.zip", "ünï.zip")]
    [InlineData("get", "attachment; filename=\"../../evil.zip\"", "evil.zip")]
    [InlineData("get", "attachment; filename=\"..\\\\..\\\\C:evil.zip\"", "C_evil.zip")]
    [InlineData("a%2F..%2Fb.zip", null, "b.zip")]
    [InlineData("", null, "download")]
    public void The_name_comes_from_the_server_or_the_link(string path, string? disposition, string expected)
    {
        using var server = new TestServer([1]) { Disposition = disposition };
        Assert.Equal(expected, LinkSource.Connect(server.Url(path), Quick).Name);
    }

    [Theory]
    [InlineData(404, "no such file")]
    [InlineData(403, "does not allow")]
    [InlineData(418, "418")]
    [InlineData(500, "500")]
    public void The_reason_shows_if_the_server_refuses(int code, string expected)
    {
        using var server = new TestServer([1]) { Code = (_, _) => code };
        Assert.Contains(expected, Assert.Throws<LinkException>(() => LinkSource.Connect(server.Url("a.zip"), Quick)).Message);
    }

    [Fact]
    public void Web_pages_and_empty_files_are_no_archives()
    {
        using var page = new TestServer([1]) { ContentType = "text/html; charset=utf-8" };
        Assert.Contains("web page", Assert.Throws<LinkException>(() => LinkSource.Connect(page.Url("a.zip"), Quick)).Message);
        using var empty = new TestServer([]);
        Assert.Contains("empty", Assert.Throws<LinkException>(() => LinkSource.Connect(empty.Url("a.zip"), Quick)).Message);
        using var other = new TestServer(Random(1000));
        Assert.Throws<UnsupportedArchiveException>(() => Open(other, path: "a.txt"));
    }

    [Theory]
    [InlineData("ftp://example.com/a.zip")]
    [InlineData("file:///etc/passwd")]
    [InlineData("a.zip")]
    [InlineData("https://")]
    [InlineData("https://name:secret@example.com/a.zip")]
    public void Other_addresses_are_refused_without_connecting(string link)
    {
        LinkException problem = Assert.Throws<LinkException>(() => LinkSource.Connect(link, Quick));
        Assert.DoesNotContain("secret", problem.Message);
    }

    [Fact]
    public void A_server_that_is_not_there_is_named()
    {
        var server = new TestServer([1]);
        string link = server.Url("a.zip");
        server.Dispose();
        Assert.StartsWith("127.0.0.1 cannot be reached.", Assert.Throws<LinkException>(() => LinkSource.Connect(link, Quick)).Message);
    }

    [Fact]
    public void Without_a_secure_connection_nothing_is_read()
    {
        using var server = new TestServer([1]);
        string link = server.Url("a.zip").Replace("http:", "https:");
        Assert.Contains("secure connection", Assert.Throws<LinkException>(() => LinkSource.Connect(link, Quick)).Message);
        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public void Requests_say_nothing_about_the_user()
    {
        using var server = new TestServer(Random(100));
        LinkSource source = LinkSource.Connect(server.Url("a.zip"), Quick);
        using HttpRangeStream stream = source.OpenStream();
        stream.ReadExactly(new byte[100]);
        string[] names = [.. server.Headers.SelectMany(h => h.Split("\r\n").Skip(1)).Where(l => l.Length > 0).Select(l => l.Split(':')[0]).Distinct().Order()];
        Assert.Equal(["Accept-Encoding", "Host", "If-Range", "Range", "User-Agent"], names);
        Assert.Contains("User-Agent: PituZip\r\n", server.Headers.First());
    }

    [Fact]
    public void Any_order_of_reads_gives_the_right_bytes_and_bounded_memory()
    {
        byte[] content = Random(40 * 1024 * 1024);
        using var server = new TestServer(content);
        using HttpRangeStream stream = LinkSource.Connect(server.Url("a.bin"), Quick).OpenStream();
        var random = new Random(3);
        var buffer = new byte[300_000];
        for (int i = 0; i < 150; i++)
        {
            int at = i % 3 == 0 ? random.Next(content.Length) : (int)stream.Position;
            int length = Math.Min(random.Next(buffer.Length), content.Length - at);
            stream.Position = at;
            stream.ReadExactly(buffer, 0, length);
            Assert.True(buffer.AsSpan(0, length).SequenceEqual(content.AsSpan(at, length)));
        }

        stream.Seek(-10, SeekOrigin.End);
        Assert.Equal(10, stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false));
        Assert.Equal(0, stream.Read(buffer));
    }

    private sealed class Stopper(CancellationTokenSource source) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value)
        {
            if (value.Completed > 1_000_000)
            {
                source.Cancel();
            }
        }
    }
}