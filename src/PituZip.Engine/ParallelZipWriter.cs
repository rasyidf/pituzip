using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.IO.Hashing;

using Microsoft.Win32.SafeHandles;

namespace PituZip.Engine;

/// <summary>Writes new zip files with .NET's zlib, and also compresses the pieces of one large file at the same time.</summary>
/// <remarks>
/// The 7-Zip library uses one processor core for each file. Here, each piece ends with a deflate sync flush, which puts it on a
/// whole byte and leaves the stream open. The pieces of a file one after another are therefore one normal deflate stream. A
/// piece cannot refer to data in the one before it, which costs a little size.
/// </remarks>
internal sealed class ParallelZipWriter : IDisposable
{
    /// <summary>Larger files are cut into pieces of this size. Pieces of 16 MiB make a file only 0.2 % smaller.</summary>
    public const int DefaultPieceBytes = 1 << 20;

    private const int MaxWaitingPieces = 4096;

    private readonly Stream _output;
    private readonly int _pieceBytes;
    private readonly long _maxWaitingBytes;
    private readonly ZLibCompressionOptions _level;
    private readonly TaskScheduler _scheduler;
    private readonly IProgress<OperationProgress>? _progress;
    private readonly CancellationToken _cancellationToken;
    private readonly CancellationTokenSource _stop;
    private readonly BlockReader _read;

    private readonly Queue<(Piece Piece, Task<Packed> Result)> _waiting = new();
    private readonly HashSet<SourceFile> _open = [];
    private readonly ConcurrentBag<MemoryStream> _workspaces = [];
    private readonly List<ZipItem> _written = [];
    private readonly List<EntryIssue> _issues = [];
    private readonly Crc32 _crc = new();
    private long _waitingBytes;
    private long _completed;
    private long _total;

    private ParallelZipWriter(Stream output, int level, int threads, int pieceBytes, IProgress<OperationProgress>? progress,
        BlockReader read, CancellationToken cancellationToken)
    {
        _output = output;
        _pieceBytes = pieceBytes;
        _maxWaitingBytes = 4L * threads * pieceBytes;
        _level = new ZLibCompressionOptions { CompressionLevel = level };
        _scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, threads).ConcurrentScheduler;
        _progress = progress;
        _read = read;
        _cancellationToken = cancellationToken;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    }

    /// <summary>Reads from a file at an offset, and returns the number of bytes, or 0 at the end.</summary>
    internal delegate int BlockReader(SafeFileHandle file, Span<byte> target, long offset);

    /// <summary>
    /// The zlib level for a new archive, or null if the 7-Zip library has to write it: for other formats and methods, and for
    /// choices that only the library knows.
    /// </summary>
    /// <param name="options">The settings of the archive.</param>
    public static int? LevelFor(CreateOptions options) =>
        options is
        {
            Format.Name: "zip",
            Method: CompressionMethod.Automatic or CompressionMethod.Deflate,
            Password: null,
            VolumeBytes: null,
            WordSize: null,
        } && string.IsNullOrWhiteSpace(options.Parameters)
            ? LevelFor(options.Strength)
            : null;

    /// <summary>Number of threads that compress. One more reads the results and writes them.</summary>
    /// <param name="options">The settings of the archive.</param>
    public static int ThreadsFor(CreateOptions options) => Math.Max(1, options.Threads ?? Environment.ProcessorCount);

    /// <summary>Writes a whole zip file.</summary>
    /// <param name="output">An empty stream that can seek.</param>
    /// <param name="items">What to put in it, without two items of the same path.</param>
    /// <param name="level">zlib level, from 1 (fastest) to 9 (smallest).</param>
    /// <param name="threads">Number of threads that compress.</param>
    /// <param name="progress">Optional receiver. Work stops soon after it blocks, which is how the app pauses.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <param name="pieceBytes">Size of the pieces.</param>
    /// <param name="read">Reads the files. Tests use it to let a part of a file fail.</param>
    /// <returns>The files that could not be read. They are not in the archive.</returns>
    public static IReadOnlyCollection<EntryIssue> Write(Stream output, IReadOnlyList<SourceItem> items, int level, int threads,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken, int pieceBytes = DefaultPieceBytes,
        BlockReader? read = null)
    {
        using var writer = new ParallelZipWriter(output, level, threads, pieceBytes, progress, read ?? RandomAccess.Read, cancellationToken);
        writer.Run(items);
        return writer._issues;
    }

    /// <summary>Stops all threads, waits for them, and closes the files. Nothing may still be reading after this.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        Task.WhenAll(_waiting.Select(w => w.Result))
            .ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
            .Wait(CancellationToken.None);
        foreach (SourceFile file in _open)
        {
            file.Dispose();
        }

        _stop.Dispose();
    }

    // Both fast levels of the 7-Zip library give the same size, and level 6 comes closest to it.
    // Maximum and Ultra stay with the library: even level 9 makes files about 4 % larger, and who chooses them wants small files.
    private static int? LevelFor(CompressionStrength strength) => strength switch
    {
        CompressionStrength.Fastest or CompressionStrength.Fast => 6,
        CompressionStrength.Normal => 9,
        _ => null,
    };

    private void Run(IReadOnlyList<SourceItem> items)
    {
        _total = items.Sum(i => i.Size);
        foreach (SourceItem item in items)
        {
            if (item.Size <= _pieceBytes)
            {
                Add(new Piece(item, null, 0, (int)item.Size, item.Size));
            }
            else
            {
                AddLarge(item);
            }
        }

        while (_waiting.Count > 0)
        {
            WriteNext();
        }

        long start = _output.Position;
        _written.ForEach(item => item.WriteCentralHeader(_output));
        ZipItem.WriteEnd(_output, _written.Count, start);
    }

    /// <summary>Opens a large file once for all its pieces, so that they come from the same file even if it is replaced meanwhile.</summary>
    private void AddLarge(SourceItem item)
    {
        SourceFile file;
        try
        {
            file = new SourceFile(item);
            _open.Add(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _issues.Add(new EntryIssue(item.DiskPath, EntryStatus.ReadError, e.Message));
            _completed += item.Size;
            return;
        }

        long offset = 0;
        do
        {
            int length = (int)Math.Min(_pieceBytes, file.Length - offset);
            Add(new Piece(item, file, offset, length, file.Length));
            offset += length;
        }
        while (offset < file.Length);
    }

    private void Add(Piece piece)
    {
        // Bounds the memory. One piece is always let through.
        while (_waiting.Count > 0 && (_waitingBytes + piece.Length > _maxWaitingBytes || _waiting.Count >= MaxWaitingPieces))
        {
            WriteNext();
        }

        _waitingBytes += piece.Length;
        _waiting.Enqueue((piece, Task.Factory.StartNew(() => Pack(piece), _stop.Token, TaskCreationOptions.None, _scheduler)));
    }

    private void WriteNext()
    {
        (Piece piece, Task<Packed> task) = _waiting.Peek();
        Packed packed = task.GetAwaiter().GetResult();
        _waiting.Dequeue();
        _waitingBytes -= piece.Length;
        if (piece is { IsLast: true, File: { } file })
        {
            _open.Remove(file);
            file.Dispose();
        }

        _cancellationToken.ThrowIfCancellationRequested();
        if (packed.Raw is null || piece.File is { IsFailed: true })
        {
            // Later pieces may have been read before the one that failed. They must not end up in the file before this one.
            Return(packed);
            SkipRest(piece, packed.Error);
            return;
        }

        if (piece.IsFirst)
        {
            _written.Add(new ZipItem(piece.Item, piece.FileLength, _output.Position));
            _crc.Reset();
        }

        ZipItem item = _written[^1];
        ReadOnlySpan<byte> raw = packed.Raw.AsSpan(0, packed.RawLength);
        ReadOnlySpan<byte> data = packed.Data is null ? raw : packed.Data.AsSpan(0, packed.DataLength);
        _crc.Append(raw);
        item.Size += raw.Length;
        item.PackedSize += data.Length;
        item.IsStored = packed.Data is null;
        if (piece.IsLast)
        {
            item.Crc = _crc.GetCurrentHashAsUInt32();
        }

        if (piece.IsFirst)
        {
            item.WriteLocalHeader(_output);
        }

        _output.Write(data);
        if (piece is { IsLast: true, IsFirst: false })
        {
            long end = _output.Position;
            _output.Position = item.Offset;
            item.WriteLocalHeader(_output);
            _output.Position = end;
        }

        Return(packed);
        Report(piece);
    }

    private static void Return(Packed packed)
    {
        if (packed.Raw is not null)
        {
            ArrayPool<byte>.Shared.Return(packed.Raw);
        }

        if (packed.Data is not null)
        {
            ArrayPool<byte>.Shared.Return(packed.Data);
        }
    }

    /// <summary>Leaves out a file that could not be read, also if the first part of it is already in the archive.</summary>
    /// <param name="piece">The piece that failed, or one after it.</param>
    /// <param name="error">The reason, or null for the pieces after it.</param>
    private void SkipRest(Piece piece, Exception? error)
    {
        if (error is not null && piece.File is not { IsFailed: true })
        {
            piece.File?.IsFailed = true;
            if (!piece.IsFirst)
            {
                _output.SetLength(_written[^1].Offset);
                _output.Position = _output.Length;
                _written.RemoveAt(_written.Count - 1);
            }

            _issues.Add(new EntryIssue(piece.Item.DiskPath, EntryStatus.ReadError, error.Message));
        }

        Report(piece);
    }

    private void Report(Piece piece)
    {
        // The last piece also counts what a file has lost since the scan.
        _completed += piece.IsLast ? piece.Item.Size - piece.Offset : piece.Length;
        _progress?.Report(new OperationProgress((ulong)_completed, (ulong)_total, piece.Item.ArchivePath)
        {
            CurrentCompleted = (ulong)(piece.Offset + piece.Length),
            CurrentTotal = (ulong)piece.FileLength,
        });
    }

    /// <summary>Reads and compresses one piece. Runs on several threads.</summary>
    private Packed Pack(Piece piece)
    {
        if (piece.Item.IsDirectory)
        {
            return new Packed([], 0, null, 0, null);
        }

        if (piece.Item.LinkData is { } link)
        {
            // Stored as it is, which every program can read.
            byte[] copy = ArrayPool<byte>.Shared.Rent(link.Length);
            link.CopyTo(copy, 0);
            return new Packed(copy, link.Length, null, 0, null);
        }

        byte[] raw = ArrayPool<byte>.Shared.Rent(piece.Length);
        int length;
        try
        {
            if (piece.File is { IsFailed: true })
            {
                ArrayPool<byte>.Shared.Return(raw);
                return default;
            }

            length = Read(piece, raw);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ArrayPool<byte>.Shared.Return(raw);
            return new Packed(null, 0, null, 0, e);
        }

        if (length == 0)
        {
            return new Packed(raw, 0, null, 0, null);
        }

        MemoryStream workspace = _workspaces.TryTake(out MemoryStream? used) ? used : new MemoryStream();
        workspace.SetLength(0);
        Compress(workspace, raw.AsSpan(0, length), piece.IsLast);

        // A file in one piece is only compressed if that helps. For a larger one it is too late to change the method.
        byte[]? data = null;
        int dataLength = (int)workspace.Length;
        if (dataLength < length || !piece.IsFirst || !piece.IsLast)
        {
            // A copy in the right size, as many results can wait at once.
            data = ArrayPool<byte>.Shared.Rent(dataLength);
            workspace.GetBuffer().AsSpan(0, dataLength).CopyTo(data);
        }

        _workspaces.Add(workspace);
        return new Packed(raw, length, data, dataLength, null);
    }

    private void Compress(MemoryStream target, ReadOnlySpan<byte> raw, bool endsStream)
    {
        long length;
        using (var deflate = new DeflateStream(target, _level, leaveOpen: true))
        {
            deflate.Write(raw);
            deflate.Flush();
            length = target.Length;
        }

        // Closing the stream adds the block that ends it. Only the last piece keeps that.
        if (!endsStream)
        {
            target.SetLength(length);
        }

        // The fast levels can make random data several percent larger.
        if (target.Length > raw.Length)
        {
            target.SetLength(0);
            WriteUncompressed(target, raw, endsStream);
        }
    }

    /// <summary>Writes deflate blocks that hold the data as it is, which adds 5 bytes for every 64 KB.</summary>
    private static void WriteUncompressed(MemoryStream target, ReadOnlySpan<byte> data, bool endsStream)
    {
        Span<byte> header = stackalloc byte[5];
        while (data.Length > 0)
        {
            int length = Math.Min(data.Length, ushort.MaxValue);
            header[0] = (byte)(endsStream && length == data.Length ? 1 : 0);
            BinaryPrimitives.WriteUInt16LittleEndian(header[1..], (ushort)length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[3..], (ushort)~length);
            target.Write(header);
            target.Write(data[..length]);
            data = data[length..];
        }
    }

    /// <summary>Reads a piece, and returns its length. A small file can have become shorter since the scan.</summary>
    private int Read(Piece piece, byte[] target)
    {
        if (piece.File is { } large)
        {
            Read(large.Handle, target.AsSpan(0, piece.Length), piece.Offset);
            return piece.Length;
        }

        using SafeFileHandle file = SourceFile.Open(piece.Item);
        int length = (int)Math.Min(piece.Length, RandomAccess.GetLength(file));
        Read(file, target.AsSpan(0, length), 0);
        return length;
    }

    private void Read(SafeFileHandle file, Span<byte> target, long offset)
    {
        while (target.Length > 0)
        {
            int count = _read(file, target, offset);
            if (count == 0)
            {
                throw new EndOfStreamException();
            }

            target = target[count..];
            offset += count;
        }
    }

    /// <summary>A file that is read in several pieces.</summary>
    private sealed class SourceFile : IDisposable
    {
        private volatile bool _isFailed;

        public SourceFile(SourceItem item)
        {
            Handle = Open(item);
            try
            {
                Length = Math.Min(item.Size, RandomAccess.GetLength(Handle));
            }
            catch
            {
                Handle.Dispose();
                throw;
            }
        }

        public SafeFileHandle Handle { get; }

        /// <summary>The size when scanned, or less if the file became shorter.</summary>
        public long Length { get; }

        /// <summary>True once a piece could not be read. The others are not needed then.</summary>
        public bool IsFailed
        {
            get => _isFailed;
            set => _isFailed = value;
        }

        // Other programs may go on writing, as with the 7-Zip library.
        public static SafeFileHandle Open(SourceItem item) =>
            File.OpenHandle(item.DiskPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        public void Dispose() => Handle.Dispose();
    }

    /// <param name="Item">The file or folder.</param>
    /// <param name="File">The open file, or null if the piece is the whole file.</param>
    /// <param name="Offset">Where the piece starts.</param>
    /// <param name="Length">Its length in bytes.</param>
    /// <param name="FileLength">Length of all pieces together.</param>
    private readonly record struct Piece(SourceItem Item, SourceFile? File, long Offset, int Length, long FileLength)
    {
        public bool IsFirst => Offset == 0;

        public bool IsLast => Offset + Length >= FileLength;
    }

    /// <param name="Raw">The data as it was read, from the shared pool. Null if it could not be read.</param>
    /// <param name="RawLength">How much of it is used.</param>
    /// <param name="Data">The compressed data, from the shared pool. Null to store the original.</param>
    /// <param name="DataLength">How much of it is used.</param>
    /// <param name="Error">Why it could not be read.</param>
    private readonly record struct Packed(byte[]? Raw, int RawLength, byte[]? Data, int DataLength, Exception? Error);
}