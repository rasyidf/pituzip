using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;

namespace PituZip.Links;

/// <summary>Asks a server for one file, or parts of it, and keeps trying for a while. For one thread at a time.</summary>
internal sealed class LinkConnection(Uri address, LinkOptions options, bool isFirst = false)
{
    // One for the whole program, as each has its own open connections. It follows links from https to http nowhere.
    private static readonly HttpClient Client = CreateClient();

    // A server that wants a longer pause is as good as gone, and the user should know.
    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(1);

    // Where the address led to. Asking there again saves a step, but such addresses are often only good for some minutes.
    private Uri? _resolved;

    /// <summary>Does something again if the connection is lost, after a pause.</summary>
    /// <param name="work">The work. It has to go on where it was.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <exception cref="LinkException">It did not come back, or the server refused.</exception>
    public T Retry<T>(Func<T> work, CancellationToken cancellationToken)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return work();
            }
            catch (HttpRequestException e) when (e.InnerException is AuthenticationException)
            {
                // A wrong certificate does not get better, and nothing goes on without one.
                throw new LinkException(Tr.Get("errors.links.notSecure", address.Host), e);
            }
            catch (Exception e) when (IsLoss(e, cancellationToken))
            {
                TimeSpan wanted = (e as BusyException)?.Wait ?? TimeSpan.Zero;
                if (attempt < options.Pauses.Count && wanted <= MaxWait)
                {
                    cancellationToken.WaitHandle.WaitOne(wanted > options.Pauses[attempt] ? wanted : options.Pauses[attempt]);
                    cancellationToken.ThrowIfCancellationRequested();
                    continue;
                }

                string reason = e is OperationCanceledException ? Tr.Get("errors.links.timeout") : e.Message;
                if (options.Lost?.Invoke(reason, cancellationToken) != true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new LinkException(isFirst ? Tr.Get("errors.links.unreachable", address.Host, reason) : Tr.Get("errors.links.lost", address.Host, reason), e);
                }

                attempt = -1;
            }
        }
    }

    /// <summary>Sends a request and waits for the start of the answer.</summary>
    /// <param name="range">The part that is wanted, or null for all of it.</param>
    /// <param name="version">The version that the part has to be of, if the server has names for them.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>An answer with the code 200 or 206.</returns>
    public HttpResponseMessage Send(RangeHeaderValue? range, RangeConditionHeaderValue? version, CancellationToken cancellationToken)
    {
        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _resolved ?? address);
            request.Headers.Range = range;
            request.Headers.IfRange = range is null ? null : version;
            HttpResponseMessage response = WithPatience(t => Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, t), cancellationToken);
            bool isKept = false;
            try
            {
                switch (response.StatusCode)
                {
                    case HttpStatusCode.OK or HttpStatusCode.PartialContent:
                        if (response.Content.Headers.ContentEncoding.Any(e => !e.Equals("identity", StringComparison.OrdinalIgnoreCase)))
                        {
                            // Parts of it would be parts of something else.
                            throw new LinkException(Tr.Get("errors.links.unusable", address.Host));
                        }

                        _resolved = response.RequestMessage?.RequestUri ?? _resolved;
                        isKept = true;
                        return response;
                    case HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError:
                        throw new BusyException(Tr.Get("errors.links.code", (int)response.StatusCode),
                            response.Headers.RetryAfter is { } after ? after.Delta ?? after.Date - DateTimeOffset.UtcNow : null);
                    case HttpStatusCode.RequestedRangeNotSatisfiable:
                        throw new LinkException(version is null ? Tr.Get("errors.links.empty") : Tr.Get("errors.links.changed"));
                    case not HttpStatusCode.OK when _resolved is not null && _resolved != address:
                        _resolved = null;
                        continue;
                    case HttpStatusCode.NotFound or HttpStatusCode.Gone:
                        throw new LinkException(Tr.Get("errors.links.notFound", address.Host));
                    case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                        throw new LinkException(Tr.Get("errors.links.refused", address.Host));
                    default:
                        throw new LinkException(Tr.Get("errors.links.answer", address.Host, (int)response.StatusCode));
                }
            }
            finally
            {
                if (!isKept)
                {
                    response.Dispose();
                }
            }
        }
    }

    /// <summary>Opens the content of an answer.</summary>
    public Stream Open(HttpResponseMessage response, CancellationToken cancellationToken) =>
        WithPatience(t => response.Content.ReadAsStreamAsync(t), cancellationToken);

    /// <summary>Reads what has arrived, or waits for the next part.</summary>
    public int Read(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) =>
        WithPatience(t => stream.ReadAsync(buffer, t).AsTask(), cancellationToken);

    /// <summary>The engine reads on its own threads and cannot wait in another way, so this blocks. Never call it on the UI thread.</summary>
    private T WithPatience<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(options.Patience);
        return work(source.Token).GetAwaiter().GetResult();
    }

    private static bool IsLoss(Exception e, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or (IOException and not LinkException);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            // Sends nothing that could tell one user from another.
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            MaxAutomaticRedirections = 10,
        })
        { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PituZip", null));
        client.DefaultRequestHeaders.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
        return client;
    }

    /// <summary>The server works, but not now.</summary>
    private sealed class BusyException(string message, TimeSpan? wait) : HttpRequestException(message)
    {
        /// <summary>How long the server wants to be left alone, if it says so.</summary>
        public TimeSpan? Wait => wait;
    }
}