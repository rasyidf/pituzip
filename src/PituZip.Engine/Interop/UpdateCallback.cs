using System.Collections.Concurrent;
using System.Runtime.InteropServices.Marshalling;

namespace PituZip.Engine.Interop;

/// <summary>Describes the new archive's items to the engine and feeds it the files from disk.</summary>
[GeneratedComClass]
internal sealed unsafe partial class UpdateCallback(
    OperationContext context,
    SevenZipLibrary library,
    IInArchive? source,
    IReadOnlyList<UpdateItem> items,
    bool encrypt,
    IProgress<OperationProgress>? progress)
    : IArchiveUpdateCallback, ICryptoGetTextPassword2, ICryptoGetTextPassword, IDisposable
{
    private const uint UnixExtensionFlag = 0x8000;
    private const uint UnixTypeFolder = 0x4000;
    private const uint UnixTypeFile = 0x8000;
    private const uint UnixTypeLink = 0xA000;

    private readonly ConcurrentQueue<EntryIssue> _issues = new();
    private readonly ConcurrentQueue<SourceFileStream> _streams = new();
    private ulong _total;
    private readonly Queue<Current> _unread = new();
    private Current? _current;

    public IReadOnlyCollection<EntryIssue> Issues => _issues;

    public int SetTotal(ulong total)
    {
        Interlocked.Exchange(ref _total, total);
        return context.IsCancelled ? HResult.Abort : HResult.Ok;
    }

    public int SetCompleted(ulong* completeValue)
    {
        ulong completed = completeValue == null ? 0 : *completeValue;
        Current? current = FindCurrent();
        return context.Run(() => progress?.Report(new OperationProgress(completed, Interlocked.Read(ref _total), current?.Path)
        {
            CurrentCompleted = (ulong)(current?.Stream.Position ?? 0),
            CurrentTotal = (ulong)(current?.Stream.Length ?? 0),
        }));
    }

    public int GetUpdateItemInfo(uint index, int* newData, int* newProps, uint* indexInArchive)
    {
        UpdateItem item = items[(int)index];
        if (newData != null)
        {
            *newData = item.Source is null ? 0 : 1;
        }

        if (newProps != null)
        {
            *newProps = item.Source is null && item.NewPath is null ? 0 : 1;
        }

        if (indexInArchive != null)
        {
            *indexInArchive = item.Entry is { } entry ? (uint)entry.Index : uint.MaxValue;
        }

        return HResult.Ok;
    }

    public int GetProperty(uint index, PropId propId, PropVariant* value)
    {
        UpdateItem item = items[(int)index];
        if (item.Entry is { } entry && !(propId == PropId.Path && item.NewPath is not null))
        {
            return source!.GetProperty((uint)entry.Index, propId, value);
        }

        value->Type = 0;
        return context.Run(() =>
        {
            if (propId == PropId.SymLink && item.Source?.LinkTarget is { } link)
            {
                PropVariant.SetString(value, library.AllocateString(link));
            }
            else if (propId == PropId.Path)
            {
                string path = item.NewPath ?? item.Source!.ArchivePath;
                PropVariant.SetString(value, library.AllocateString(path.Replace('/', Path.DirectorySeparatorChar)));
            }
            else if (item.Source is { } file)
            {
                Describe(file, propId, value);
            }
        });
    }

    public int GetStream(uint index, out ISequentialInStream? inStream)
    {
        ISequentialInStream? result = null;
        bool skip = false;
        int hr = context.Run(() =>
        {
            SourceItem file = items[(int)index].Source!;
            if (file.IsDirectory)
            {
                return;
            }

            if (file.LinkData is { } link)
            {
                result = new InStreamAdapter(new MemoryStream(link)) { Context = context };
                return;
            }

            try
            {
                var stream = new SourceFileStream(file.DiskPath, file.Size);
                _streams.Enqueue(stream);
                lock (_unread)
                {
                    _unread.Enqueue(new Current(file.ArchivePath, stream));
                }

                result = new InStreamAdapter(stream) { Context = context };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _issues.Enqueue(new EntryIssue(file.DiskPath, EntryStatus.ReadError, e.Message));
                skip = true;
            }
        });
        inStream = result;
        return hr == HResult.Ok && skip ? HResult.False : hr;
    }

    public int SetOperationResult(int operationResult) => context.IsCancelled ? HResult.Abort : HResult.Ok;

    public int CryptoGetTextPassword2(int* passwordIsDefined, nint* password)
    {
        *password = 0;
        if (passwordIsDefined != null)
        {
            *passwordIsDefined = encrypt ? 1 : 0;
        }

        return encrypt ? context.GetPassword(password) : HResult.Ok;
    }

    // Asked when a solid block has to be unpacked and packed again.
    public int CryptoGetTextPassword(nint* password) => context.GetPassword(password);

    /// <summary>Closes files the engine did not read to the end.</summary>
    public void Dispose()
    {
        foreach (SourceFileStream stream in _streams)
        {
            stream.Dispose();
        }
    }

    /// <summary>
    /// The first file that was not read to the end, or the last one that was. The engine can read several at once, and those
    /// that it opened later would only show up at their start.
    /// </summary>
    private Current? FindCurrent()
    {
        lock (_unread)
        {
            while (_unread.TryPeek(out Current? first))
            {
                _current = first;
                if (first.Stream.Position < first.Stream.Length)
                {
                    break;
                }

                _unread.Dequeue();
            }

            return _current;
        }
    }

    /// <summary>A file that the engine reads. How much of it was read says how far it is.</summary>
    private sealed record Current(string Path, SourceFileStream Stream);

    private static void Describe(SourceItem file, PropId propId, PropVariant* value)
    {
        uint? unixMode = file.UnixMode is { } mode ? (uint)mode | (file.LinkTarget is not null ? UnixTypeLink : file.IsDirectory ? UnixTypeFolder : UnixTypeFile) : null;
        switch (propId)
        {
            case PropId.IsDir:
                PropVariant.Set(value, file.IsDirectory);
                break;
            case PropId.Size:
                PropVariant.Set(value, (ulong)file.Size);
                break;
            case PropId.MTime when file.ModifiedUtc.Year > 1601:
                PropVariant.Set(value, file.ModifiedUtc);
                break;
            case PropId.PosixAttrib when unixMode is not null:
                PropVariant.Set(value, unixMode.Value);
                break;
            case PropId.Attrib when unixMode is not null:
                FileAttributes basic = file.IsDirectory ? FileAttributes.Directory : FileAttributes.Archive;
                PropVariant.Set(value, (uint)basic | UnixExtensionFlag | (unixMode.Value << 16));
                break;
            case PropId.Attrib:
                PropVariant.Set(value, (uint)file.Attributes);
                break;
        }
    }
}

/// <summary>
/// Reads a file up to the size it had when scanned, and closes it at that point. The engine may hold many
/// inputs at once without saying when it is done with one, so waiting for that could run out of file handles.
/// Seeking back opens the file again.
/// </summary>
internal sealed class SourceFileStream : Stream
{
    private readonly string _path;
    private readonly Lock _lock = new();
    private FileStream? _file;
    private long _position;
    private bool _disposed;

    public SourceFileStream(string path, long size)
    {
        _path = path;
        _file = Open(path);
        Length = Math.Min(size, _file.Length);
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length { get; }

    public override long Position
    {
        get => _position;
        set => _position = value;
    }

    public override int Read(Span<byte> buffer)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            long left = Length - _position;
            if (left <= 0 || buffer.IsEmpty)
            {
                Close(ref _file);
                return 0;
            }

            _file ??= Open(_path);
            _file.Position = _position;
            int read = _file.Read(buffer[..(int)Math.Min(left, buffer.Length)]);
            _position += read;
            if (_position >= Length)
            {
                Close(ref _file);
            }

            return read;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override long Seek(long offset, SeekOrigin origin)
    {
        long position = offset + origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => _position,
            _ => Length,
        };
        ArgumentOutOfRangeException.ThrowIfNegative(position, nameof(offset));
        return _position = position;
    }

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        lock (_lock)
        {
            _disposed = true;
            Close(ref _file);
        }

        base.Dispose(disposing);
    }

    // Without a buffer, as the engine has its own.
    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
        bufferSize: 0);

    private static void Close(ref FileStream? file)
    {
        file?.Dispose();
        file = null;
    }
}