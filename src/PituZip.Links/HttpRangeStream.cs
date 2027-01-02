using System.Net;
using System.Net.Http.Headers;

using PituZip.Engine;

namespace PituZip.Links;

/// <summary>
/// A file on a server as a stream that can seek. It fetches what is read, keeps the last parts in memory, and reads on in one
/// answer as long as the parts are in order. After a short loss of the connection, it goes on by itself.
/// </summary>
public sealed class HttpRangeStream : Stream, ICancellableStream
{
    // Small, as jumping from file to file needs only some bytes of each.
    internal const int BlockSize = 64 * 1024;

    // 32 MB, so that memory stays the same for a file of any size.
    private const int MaxKept = 512;

    // Asking for 64 MB at a time is enough to keep a fast connection busy.
    private const int MaxRun = 1024;

    // A gap up to this is fetched too, as that is faster than another request.
    private const int MaxGap = 4;

    private readonly LinkConnection _connection;
    private readonly RangeConditionHeaderValue? _version;
    private readonly long _length;
    private readonly Dictionary<long, LinkedListNode<(long Index, byte[] Data)>> _kept = [];

    // The last used first.
    private readonly LinkedList<(long Index, byte[] Data)> _order = new();

    // The answer that is being read, and which blocks it has.
    private HttpResponseMessage? _response;
    private Stream? _content;
    private long _runStart = -1;
    private long _next;
    private long _runEnd;
    private bool _disposed;

    internal HttpRangeStream(LinkConnection connection, long length, RangeConditionHeaderValue? version)
    {
        _connection = connection;
        _length = length;
        _version = version;
    }

    /// <summary>Bytes that were fetched so far.</summary>
    public long Fetched { get; private set; }

    /// <summary>Requests that were sent so far.</summary>
    public int Requests { get; private set; }

    /// <inheritdoc />
    public CancellationToken CancellationToken { get; set; }

    /// <inheritdoc />
    public override bool CanRead => !_disposed;

    /// <inheritdoc />
    public override bool CanSeek => !_disposed;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _length;

    /// <inheritdoc />
    public override long Position
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Position >= _length || buffer.IsEmpty)
        {
            return 0;
        }

        CancellationToken.ThrowIfCancellationRequested();
        byte[] block = FindBlock(Position / BlockSize);
        ReadOnlySpan<byte> rest = block.AsSpan((int)(Position % BlockSize));
        int count = Math.Min(rest.Length, buffer.Length);
        rest[..count].CopyTo(buffer);
        Position += count;
        return count;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        long position = offset + (origin switch { SeekOrigin.Current => Position, SeekOrigin.End => _length, _ => 0 });
        return position < 0 ? throw new IOException("An attempt was made to move before the start of the stream.") : Position = position;
    }

    /// <inheritdoc />
    public override void Flush() { }

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        _disposed = true;
        EndRun();
        base.Dispose(disposing);
    }

    private byte[] FindBlock(long index)
    {
        if (_kept.TryGetValue(index, out LinkedListNode<(long Index, byte[] Data)>? node))
        {
            _order.Remove(node);
            _order.AddFirst(node);
            return node.Value.Data;
        }

        return _connection.Retry(() => Fetch(index), CancellationToken);
    }

    private byte[] Fetch(long index)
    {
        try
        {
            if (_content is null || index < _next || index >= _runEnd || index - _next > MaxGap)
            {
                StartRun(index);
            }

            byte[] block;
            do
            {
                block = ReadBlock();
                Keep(_next++, block);
            }
            while (_next <= index);

            if (_next == _runEnd)
            {
                EndRun();
            }

            return block;
        }
        catch
        {
            EndRun();
            throw;
        }
    }

    /// <summary>Asks for a block and those after it. The more was read in order until now, the more that are.</summary>
    private void StartRun(long index)
    {
        bool isNext = _runStart >= 0 && index >= _runStart && index <= _next;
        long count = isNext ? Math.Clamp((_next - _runStart) * 2, 1, MaxRun) : 1;
        EndRun();
        long first = index * BlockSize;
        long last = Math.Min(first + (count * BlockSize), _length) - 1;
        Requests++;
        _response = _connection.Send(new RangeHeaderValue(first, last), _version, CancellationToken);
        if (_response.StatusCode != HttpStatusCode.PartialContent || _response.Content.Headers.ContentRange is not { } range
            || range.Length != _length || range.From != first || range.To != last)
        {
            // All of it, or a part of something with another size.
            throw new LinkException(Tr.Get("errors.links.changed"));
        }

        _content = _connection.Open(_response, CancellationToken);
        _runStart = _next = index;
        _runEnd = (last / BlockSize) + 1;
    }

    private byte[] ReadBlock()
    {
        var block = new byte[(int)Math.Min(BlockSize, _length - (_next * BlockSize))];
        for (int done = 0; done < block.Length;)
        {
            int read = _connection.Read(_content!, block.AsMemory(done), CancellationToken);
            if (read == 0)
            {
                throw new EndOfStreamException();
            }

            done += read;
            Fetched += read;
        }

        return block;
    }

    private void Keep(long index, byte[] block)
    {
        if (_kept.Remove(index, out LinkedListNode<(long Index, byte[] Data)>? old))
        {
            _order.Remove(old);
        }

        if (_kept.Count >= MaxKept)
        {
            _kept.Remove(_order.Last!.Value.Index);
            _order.RemoveLast();
        }

        _kept.Add(index, _order.AddFirst((index, block)));
    }

    private void EndRun()
    {
        _content?.Dispose();
        _response?.Dispose();
        _content = null;
        _response = null;
    }
}