using System.Net;
using System.Net.Http.Headers;

using PituZip.Engine;

namespace PituZip.Links;

/// <summary>A file on a web server: what it is called, how large it is, and how it can be read.</summary>
public sealed class LinkSource
{
    private const int MaxName = 200;

    private readonly LinkOptions _options;
    private readonly RangeConditionHeaderValue? _version;

    private LinkSource(Uri address, LinkOptions options, HttpResponseMessage response)
    {
        Address = address;
        _options = options;
        HttpContentHeaders headers = response.Content.Headers;
        HasRanges = response.StatusCode == HttpStatusCode.PartialContent && headers.ContentRange is { HasLength: true };
        Size = HasRanges ? headers.ContentRange!.Length : response.StatusCode == HttpStatusCode.OK ? headers.ContentLength : null;
        Name = FindName(headers.ContentDisposition, address, response.RequestMessage?.RequestUri);

        // A weak tag is for pages that only look the same, so it says nothing about single bytes.
        _version = response.Headers.ETag is { IsWeak: false } tag ? new RangeConditionHeaderValue(tag)
            : headers.LastModified is { } date ? new RangeConditionHeaderValue(date) : null;
    }

    /// <summary>The address that the user gave.</summary>
    public Uri Address { get; }

    /// <summary>A name for the file, without a folder.</summary>
    public string Name { get; }

    /// <summary>Size in bytes, or null if the server does not say.</summary>
    public long? Size { get; }

    /// <summary>True if the server sends parts of the file. Otherwise it has to be fetched as a whole.</summary>
    public bool HasRanges { get; }

    /// <summary>True if a text is a link and not a path.</summary>
    public static bool IsLink(string text) =>
        text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Asks the server about a file, without fetching it.</summary>
    /// <param name="link">The address, with http or https.</param>
    /// <param name="options">How long to wait.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <exception cref="LinkException">The link is wrong, leads to a web page, or the server does not answer.</exception>
    public static LinkSource Connect(string link, LinkOptions options, CancellationToken cancellationToken = default)
    {
        link = link.Trim();
        if (!IsLink(link) || !Uri.TryCreate(link, UriKind.Absolute, out Uri? address) || address.Host.Length == 0)
        {
            throw new LinkException(Tr.Get("errors.links.notALink"));
        }

        if (address.UserInfo.Length > 0)
        {
            throw new LinkException(Tr.Get("errors.links.hasPassword"));
        }

        // A wrong name should not take half a minute to find out.
        LinkOptions quick = options with { Pauses = [.. options.Pauses.Take(1)], Lost = null };
        var connection = new LinkConnection(address, quick, isFirst: true);
        return connection.Retry(() =>
        {
            using HttpResponseMessage response = connection.Send(new RangeHeaderValue(0, 0), null, cancellationToken);
            return response.Content.Headers.ContentType?.MediaType is "text/html" or "application/xhtml+xml"
                ? throw new LinkException(Tr.Get("errors.links.webPage"))
                : new LinkSource(address, options, response);
        }, cancellationToken);
    }

    /// <summary>Reads the file where it is. Only what is needed is fetched.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasRanges"/> is false.</exception>
    public HttpRangeStream OpenStream() => HasRanges
        ? new HttpRangeStream(new LinkConnection(Address, _options), Size!.Value, _version)
        : throw new InvalidOperationException("The server does not send parts of the file.");

    /// <summary>Fetches the whole file, and marks it as coming from the internet. Leaves nothing behind if it fails.</summary>
    /// <param name="path">Where to write it. Must not exist.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <exception cref="LinkException">The connection was lost, or the file changed on the server.</exception>
    public void Download(string path, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (Size > FreeSpace(path))
        {
            throw new LinkException(Tr.Get("errors.links.noSpace", Name));
        }

        bool isComplete = false;
        try
        {
            using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                if (HasRanges)
                {
                    using HttpRangeStream source = OpenStream();
                    source.CancellationToken = cancellationToken;
                    Copy(buffer => source.Read(buffer.Span), target, progress, cancellationToken);
                }
                else
                {
                    var connection = new LinkConnection(Address, _options);
                    connection.Retry(() =>
                    {
                        // Without parts, the only way to go on is from the start.
                        target.SetLength(0);
                        using HttpResponseMessage response = connection.Send(null, null, cancellationToken);
                        using Stream source = connection.Open(response, cancellationToken);
                        Copy(buffer => connection.Read(source, buffer, cancellationToken), target, progress, cancellationToken);
                        return true;
                    }, cancellationToken);
                }
            }

            DownloadMark.Add(path);
            isComplete = true;
        }
        finally
        {
            if (!isComplete)
            {
                File.Delete(path);
            }
        }
    }

    private static long FreeSpace(string path)
    {
        try
        {
            return new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(path)! : Path.GetDirectoryName(path)!).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A network folder, for example. Writing finds out.
            return long.MaxValue;
        }
    }

    private void Copy(Func<Memory<byte>, int> read, FileStream target, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        ulong done = 0;
        for (int length; (length = read(buffer)) > 0;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                target.Write(buffer, 0, length);
            }
            catch (IOException e)
            {
                // A full disk is no lost connection, so this must not be tried again.
                throw new LinkException(e.Message, e);
            }

            done += (ulong)length;
            progress?.Report(new OperationProgress(done, (ulong)(Size ?? 0), Name));
        }
    }

    /// <summary>Finds a name that is safe to use on the disk. The server can send anything.</summary>
    private static string FindName(ContentDispositionHeaderValue? disposition, Uri address, Uri? resolved)
    {
        string?[] names = [disposition?.FileNameStar, disposition?.FileName?.Trim('"'), LastPart(address), resolved is null ? null : LastPart(resolved)];
        string[] clean = [.. names.Select(Clean).Where(n => n.Length > 0)];
        return clean.FirstOrDefault(n => Path.GetExtension(n).Length > 1) ?? clean.FirstOrDefault() ?? "download";
    }

    private static string LastPart(Uri address) => Uri.UnescapeDataString(address.Segments[^1]);

    private static string Clean(string? name)
    {
        string last = (name ?? string.Empty).Split('/', '\\')[^1];
        last = string.Concat(last.Select(c => char.IsControl(c) || "<>:\"|?*".Contains(c) ? '_' : c)).Trim(' ', '.');
        if (last.Length <= MaxName)
        {
            return last;
        }

        // The end has the extension.
        string extension = Path.GetExtension(last);
        return extension.Length > 20 ? last[..MaxName] : last[..(MaxName - extension.Length)] + extension;
    }
}