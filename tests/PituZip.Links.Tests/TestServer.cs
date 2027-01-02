using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace PituZip.Links.Tests;

/// <summary>A small web server on this computer that can misbehave on purpose.</summary>
internal sealed partial class TestServer : IDisposable
{
    private const int Piece = 16 * 1024;

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private int _requests;
    private long _sent;

    /// <summary>Starts a server with one file, which has any path.</summary>
    public TestServer(byte[] content)
    {
        Content = content;
        _listener.Start();
        _ = AcceptAsync();
    }

    public byte[] Content { get; set; }

    public string? ETag { get; set; } = "\"one\"";

    public string ContentType { get; set; } = "application/octet-stream";

    public string? Disposition { get; set; }

    /// <summary>False for a server that always sends all of it.</summary>
    public bool HasRanges { get; set; } = true;

    /// <summary>False to leave out the size.</summary>
    public bool SaysSize { get; set; } = true;

    public TimeSpan Delay { get; set; }

    /// <summary>Gives another code for some requests, by their path and number. Null for none.</summary>
    public Func<string, int, int?>? Code { get; set; }

    /// <summary>Where a path leads to, or null if the file is there.</summary>
    public Func<string, string?>? Redirect { get; set; }

    /// <summary>How many bytes of an answer are sent before the connection is cut, by the number of the request. Null for all.</summary>
    public Func<int, int?>? CutAfter { get; set; }

    /// <summary>True to send nothing any more, but to keep the connection open.</summary>
    public bool IsSilent { get; set; }

    public int Requests => _requests;

    /// <summary>Bytes of content that were sent.</summary>
    public long Sent => Interlocked.Read(ref _sent);

    public ConcurrentQueue<string> Headers { get; } = new();

    public string Url(string path) => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{path}";

    public void Reset()
    {
        _requests = 0;
        _sent = 0;
        Headers.Clear();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                _ = ServeAsync(await _listener.AcceptTcpClientAsync(_stop.Token));
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                NetworkStream stream = client.GetStream();
                while (await ReadHeadersAsync(stream) is { } headers && await AnswerAsync(stream, headers))
                {
                }
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The other side is done.
        }
    }

    private async Task<string?> ReadHeadersAsync(NetworkStream stream)
    {
        var text = new StringBuilder();
        var one = new byte[1];
        while (!text.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (await stream.ReadAsync(one, _stop.Token) == 0)
            {
                return null;
            }

            if (text.Length == 0 && one[0] == 0x16)
            {
                // The start of a secure connection, which this server does not have. All of it is read first, as Windows
                // resets a connection that is closed with something unread, and the client never sees the answer.
                var rest = new byte[4];
                await stream.ReadExactlyAsync(rest, _stop.Token);
                await stream.ReadExactlyAsync(new byte[(rest[2] << 8) | rest[3]], _stop.Token);
                await WriteAsync(stream, "HTTP/1.1 400 No\r\n\r\n");
                return null;
            }

            text.Append((char)one[0]);
        }

        return text.ToString();
    }

    /// <summary>Sends an answer. Returns false if the connection has to be closed after it.</summary>
    private async Task<bool> AnswerAsync(NetworkStream stream, string headers)
    {
        int number = Interlocked.Increment(ref _requests);
        Headers.Enqueue(headers);
        string path = headers.Split(' ')[1].TrimStart('/');
        await Task.Delay(Delay, _stop.Token);
        if (IsSilent)
        {
            await Task.Delay(Timeout.Infinite, _stop.Token);
        }

        if (Redirect?.Invoke(path) is { } target)
        {
            await WriteAsync(stream, $"HTTP/1.1 302 Found\r\nLocation: {Url(target)}\r\nContent-Length: 0\r\n\r\n");
            return true;
        }

        if (Code?.Invoke(path, number) is { } code)
        {
            await WriteAsync(stream, $"HTTP/1.1 {code} No\r\nContent-Length: 0\r\n\r\n");
            return true;
        }

        byte[] content = Content;
        int first = 0, last = content.Length - 1;
        bool isPart = HasRanges && Range().Match(headers) is { Success: true } range
            && (IfRange().Match(headers) is not { Success: true } version || version.Groups[1].Value == ETag);
        if (isPart)
        {
            Match match = Range().Match(headers);
            first = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            last = Math.Min(last, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
            if (first > last)
            {
                await WriteAsync(stream, "HTTP/1.1 416 No\r\nContent-Length: 0\r\n\r\n");
                return true;
            }
        }

        var answer = new StringBuilder(isPart ? $"HTTP/1.1 206 Partial Content\r\nContent-Range: bytes {first}-{last}/{content.Length}\r\n" : "HTTP/1.1 200 OK\r\n");
        answer.Append(CultureInfo.InvariantCulture, $"Content-Type: {ContentType}\r\n");
        answer.Append(ETag is null ? "" : $"ETag: {ETag}\r\n");
        answer.Append(Disposition is null ? "" : $"Content-Disposition: {Disposition}\r\n");
        answer.Append(SaysSize ? $"Content-Length: {last - first + 1}\r\n" : "Connection: close\r\n");
        await WriteAsync(stream, answer.Append("\r\n").ToString());
        int? cut = CutAfter?.Invoke(number);
        int end = cut is { } bytes ? Math.Min(last + 1, first + bytes) : last + 1;
        for (int at = first; at < end; at += Piece)
        {
            int length = Math.Min(Piece, end - at);
            await stream.WriteAsync(content.AsMemory(at, length), _stop.Token);
            Interlocked.Add(ref _sent, length);
        }

        return cut is null && SaysSize;
    }

    private async Task WriteAsync(NetworkStream stream, string text) => await stream.WriteAsync(Encoding.ASCII.GetBytes(text), _stop.Token);

    [GeneratedRegex(@"^Range: bytes=(\d+)-(\d+)\r$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex Range();

    [GeneratedRegex(@"^If-Range: (.+)\r$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex IfRange();
}