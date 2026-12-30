using System.Globalization;

namespace SevenZip.Engine;

/// <summary>
/// One file cut into numbered parts: name.001, name.002 and so on. Used for reading and for writing. Only one part is
/// open at a time, as there may be thousands.
/// </summary>
public sealed class SplitFile : Stream
{
    private readonly string? _basePath;
    private readonly long _partSize;
    private readonly List<string> _paths;
    private readonly List<long> _starts = [];
    private FileStream? _current;
    private int _currentIndex = -1;
    private long _length;

    private SplitFile(IReadOnlyList<string> parts)
    {
        _paths = [.. parts];
        foreach (string part in parts)
        {
            _starts.Add(_length);
            _length += new FileInfo(part).Length;
        }
    }

    private SplitFile(string basePath, long partSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(partSize);
        _basePath = basePath;
        _partSize = partSize;
        _paths = [];
        AddPart();
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => true;

    /// <inheritdoc />
    public override bool CanWrite => _basePath is not null;

    /// <inheritdoc />
    public override long Length => _length;

    /// <inheritdoc />
    public override long Position { get; set; }

    /// <summary>Path of a part, counted from 1.</summary>
    public static string PartPath(string wholePath, int number) =>
        $"{wholePath}.{number.ToString("000", CultureInfo.InvariantCulture)}";

    /// <summary>The path without the number if this is a first part, or null.</summary>
    public static string? WholePath(string path) => path.EndsWith(".001", StringComparison.Ordinal) && Path.GetFileName(path).Length > 4 ? path[..^4] : null;

    /// <summary>True if a path is a part of the file that was cut.</summary>
    public static bool IsPartOf(string path, string wholePath) =>
        path.Length >= wholePath.Length + 4 && path.StartsWith(wholePath + ".", StringComparison.Ordinal)
        && path.AsSpan(wholePath.Length + 1).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>The parts on disk, in order, up to the first that is missing.</summary>
    public static IReadOnlyList<string> FindParts(string wholePath)
    {
        var parts = new List<string>();
        while (File.Exists(PartPath(wholePath, parts.Count + 1)))
        {
            parts.Add(PartPath(wholePath, parts.Count + 1));
        }

        return parts;
    }

    /// <summary>Reads parts as one file.</summary>
    internal static SplitFile OpenRead(IReadOnlyList<string> parts) => new(parts);

    /// <summary>Writes a file as parts of a given size.</summary>
    internal static SplitFile Create(string wholePath, long partSize) => new(wholePath, partSize);

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (Position >= _length || buffer.IsEmpty)
        {
            return 0;
        }

        // Empty parts share their start with the next one; the last of them has the data.
        int index = _starts.BinarySearch(Position);
        index = index < 0 ? ~index - 1 : index;
        while (index + 1 < _starts.Count && _starts[index + 1] <= Position)
        {
            index++;
        }

        FileStream part = Open(index);
        part.Position = Position - _starts[index];
        int read = part.Read(buffer);
        Position += read;
        return read;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (!CanWrite)
        {
            throw new NotSupportedException();
        }

        if (Position > _length)
        {
            SetLength(Position);
        }

        while (!buffer.IsEmpty)
        {
            int index = checked((int)(Position / _partSize));
            while (index >= _paths.Count)
            {
                AddPart();
            }

            FileStream part = Open(index);
            part.Position = Position % _partSize;
            int count = (int)Math.Min(buffer.Length, _partSize - part.Position);
            part.Write(buffer[..count]);
            buffer = buffer[count..];
            Position += count;
            _length = Math.Max(_length, Position);
        }
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        long position = offset + origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => Position,
            _ => _length,
        };
        ArgumentOutOfRangeException.ThrowIfNegative(position, nameof(offset));
        return Position = position;
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        if (!CanWrite)
        {
            throw new NotSupportedException();
        }

        int last = value == 0 ? 0 : checked((int)((value - 1) / _partSize));
        while (_paths.Count > last + 1)
        {
            ClosePart();
            File.Delete(_paths[^1]);
            _paths.RemoveAt(_paths.Count - 1);
            _starts.RemoveAt(_starts.Count - 1);
        }

        while (_paths.Count <= last)
        {
            Open(_paths.Count - 1).SetLength(_partSize);
            AddPart();
        }

        Open(last).SetLength(value - last * _partSize);
        _length = value;
    }

    /// <inheritdoc />
    public override void Flush() => _current?.Flush();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        ClosePart();
        base.Dispose(disposing);
    }

    private void AddPart()
    {
        ClosePart();
        string path = PartPath(_basePath!, _paths.Count + 1);
        _current = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
        _currentIndex = _paths.Count;
        _starts.Add(_paths.Count * _partSize);
        _paths.Add(path);
    }

    private FileStream Open(int index)
    {
        if (_current is null || _currentIndex != index)
        {
            ClosePart();
            _current = new FileStream(_paths[index], FileMode.Open, CanWrite ? FileAccess.ReadWrite : FileAccess.Read, FileShare.Read);
            _currentIndex = index;
        }

        return _current;
    }

    private void ClosePart()
    {
        if (_current is { } file)
        {
            _current = null;
            if (CanWrite)
            {
                file.Flush(flushToDisk: true);
            }

            file.Dispose();
        }
    }
}