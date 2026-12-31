using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;

using PituZip.Engine;

namespace PituZip.Prototypes.ParallelZip;

/// <summary>
/// Deprecated: the engine now writes zip files this way itself. Kept to compare levels and sizes of pieces, which the engine
/// does not let you choose.
/// </summary>
/// <remarks>
/// Each piece ends with a deflate sync flush, which puts it on a whole byte and leaves the stream open. The pieces of a file
/// one after another are therefore one normal deflate stream. A piece cannot refer to data in the one before it, which costs
/// a little size.
/// </remarks>
[Obsolete("Use SevenZipLibrary.Create.")]
public static class ParallelZipWriter
{
    private const int MaxWaitingPieces = 4096;

    /// <summary>Creates a zip file. It appears at <paramref name="path"/> only once it is complete.</summary>
    /// <param name="path">Where to write it. An existing file is not replaced.</param>
    /// <param name="items">What to put in it; see <see cref="SourceScan"/>.</param>
    /// <param name="options">Level, piece size and threads.</param>
    /// <param name="cancellationToken">Stops the run and leaves nothing behind.</param>
    /// <exception cref="IOException">The target exists, or a file cannot be read or changed since the scan.</exception>
    public static void Create(string path, IReadOnlyList<SourceItem> items, ParallelZipOptions options,
        CancellationToken cancellationToken = default)
    {
        Console.Error.WriteLine("warning: ParallelZipWriter is deprecated. Use SevenZipLibrary.Create.");
        ArgumentOutOfRangeException.ThrowIfLessThan(options.ChunkBytes, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Threads, 1);
        path = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.7zpart.zip");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                Write(output, items, options, cancellationToken);
                output.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void Write(FileStream output, IReadOnlyList<SourceItem> items, ParallelZipOptions options,
        CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        TaskScheduler scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, options.Threads).ConcurrentScheduler;
        var level = new ZLibCompressionOptions { CompressionLevel = options.Level };
        var waiting = new Queue<(Piece Piece, Task<Packed> Result)>();
        var written = new List<ZipItem>(items.Count);
        var crc = new Crc32();
        long maxBytes = 4L * options.Threads * options.ChunkBytes;
        long waitingBytes = 0;
        try
        {
            foreach (Piece piece in Split(items, options.ChunkBytes))
            {
                // Bounds the memory. One piece is always let through.
                while (waiting.Count > 0 && (waitingBytes + piece.Length > maxBytes || waiting.Count >= MaxWaitingPieces))
                {
                    WriteNext();
                }

                waitingBytes += piece.Length;
                waiting.Enqueue((piece, Task.Factory.StartNew(() => Pack(piece, level), stop.Token, TaskCreationOptions.None, scheduler)));
            }

            while (waiting.Count > 0)
            {
                WriteNext();
            }
        }
        catch
        {
            // Nothing may still be reading when this returns.
            stop.Cancel();
            Task.WhenAll(waiting.Select(w => w.Result)).ContinueWith(static t => _ = t.Exception, TaskScheduler.Default).Wait(CancellationToken.None);
            throw;
        }

        long start = output.Position;
        written.ForEach(item => item.WriteCentralHeader(output));
        ZipItem.WriteEnd(output, written.Count, start);

        void WriteNext()
        {
            (Piece piece, Task<Packed> task) = waiting.Peek();
            Packed packed = task.GetAwaiter().GetResult();
            waiting.Dequeue();
            waitingBytes -= piece.Length;
            cancellationToken.ThrowIfCancellationRequested();

            if (piece.IsFirst)
            {
                written.Add(new ZipItem(piece.Item, output.Position));
                crc.Reset();
            }

            ZipItem item = written[^1];
            crc.Append(packed.Raw.AsSpan(0, piece.Length));
            item.Size += piece.Length;

            // A file in one piece is only compressed if that helps. For a larger one it is too late to change the method.
            bool store = piece.IsFirst && piece.IsLast && packed.Data.Length >= piece.Length;
            ReadOnlySpan<byte> data = store ? packed.Raw.AsSpan(0, piece.Length) : packed.Data.GetBuffer().AsSpan(0, (int)packed.Data.Length);
            item.IsStored = store;
            item.PackedSize += data.Length;
            if (piece.IsLast)
            {
                item.Crc = crc.GetCurrentHashAsUInt32();
            }

            if (piece.IsFirst)
            {
                item.WriteLocalHeader(output);
            }

            output.Write(data);
            if (piece is { IsLast: true, IsFirst: false })
            {
                long end = output.Position;
                output.Position = item.Offset;
                item.WriteLocalHeader(output);
                output.Position = end;
            }

            ArrayPool<byte>.Shared.Return(packed.Raw);
        }
    }

    private static IEnumerable<Piece> Split(IReadOnlyList<SourceItem> items, int chunkBytes)
    {
        foreach (SourceItem item in items)
        {
            long offset = 0;
            do
            {
                int length = (int)Math.Min(chunkBytes, item.Size - offset);
                yield return new Piece(item, offset, length);
                offset += length;
            }
            while (offset < item.Size);
        }
    }

    private static Packed Pack(Piece piece, ZLibCompressionOptions level)
    {
        byte[] raw = ArrayPool<byte>.Shared.Rent(piece.Length);
        if (!piece.Item.IsDirectory)
        {
            Read(piece, raw.AsSpan(0, piece.Length));
        }

        var data = new MemoryStream(piece.Length / 2);
        if (piece.Length > 0)
        {
            long length;
            using (var deflate = new DeflateStream(data, level, leaveOpen: true))
            {
                deflate.Write(raw, 0, piece.Length);
                deflate.Flush();
                length = data.Length;
            }

            // Closing the stream adds the block that ends it. Only the last piece keeps that.
            if (!piece.IsLast)
            {
                data.SetLength(length);
            }

            // The fast levels can make random data several percent larger.
            if (data.Length > piece.Length)
            {
                data.SetLength(0);
                WriteUncompressed(data, raw.AsSpan(0, piece.Length), piece.IsLast);
            }
        }

        return new Packed(raw, data);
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

    private static void Read(Piece piece, Span<byte> target)
    {
        SourceItem item = piece.Item;
        using Microsoft.Win32.SafeHandles.SafeFileHandle file = File.OpenHandle(item.DiskPath);

        // Pieces are read at different times. Without this, a file could end up half old and half new.
        if (RandomAccess.GetLength(file) != item.Size || File.GetLastWriteTimeUtc(file) != item.ModifiedUtc)
        {
            throw new IOException($"'{item.DiskPath}' was changed while it was being added.");
        }

        int done = 0;
        while (done < target.Length)
        {
            int count = RandomAccess.Read(file, target[done..], piece.Offset + done);
            if (count == 0)
            {
                throw new EndOfStreamException($"'{item.DiskPath}' became shorter while it was being added.");
            }

            done += count;
        }
    }

    private readonly record struct Piece(SourceItem Item, long Offset, int Length)
    {
        public bool IsFirst => Offset == 0;

        public bool IsLast => Offset + Length >= Item.Size;
    }

    /// <param name="Raw">The data as it was read, from the shared pool.</param>
    /// <param name="Data">The compressed data.</param>
    private readonly record struct Packed(byte[] Raw, MemoryStream Data);
}