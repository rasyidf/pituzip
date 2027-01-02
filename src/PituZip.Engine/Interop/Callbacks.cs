using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices.Marshalling;

namespace PituZip.Engine.Interop;

/// <summary>
/// State shared by the objects handed to the engine during one operation. Exceptions must not
/// cross into native code, so they are stored here and rethrown once the engine returns.
/// </summary>
internal sealed class OperationContext(SevenZipLibrary library, string? password, CancellationToken cancellationToken)
{
    private ExceptionDispatchInfo? _error;

    public bool PasswordRequested { get; private set; }

    public CancellationToken CancellationToken => cancellationToken;

    public bool HasPassword => password is not null;

    public bool IsCancelled => cancellationToken.IsCancellationRequested;

    /// <summary>Runs a callback body, turning cancellation and exceptions into engine result codes.</summary>
    public int Run(Action body)
    {
        if (IsCancelled)
        {
            return HResult.Abort;
        }

        try
        {
            body();
            return HResult.Ok;
        }
        catch (Exception e)
        {
            Interlocked.CompareExchange(ref _error, ExceptionDispatchInfo.Capture(e), null);
            return HResult.Fail;
        }
    }

    public unsafe int GetPassword(nint* result)
    {
        *result = 0;
        PasswordRequested = true;
        if (password is null)
        {
            return HResult.Abort;
        }

        *result = library.AllocateString(password);
        return *result == 0 ? HResult.Fail : HResult.Ok;
    }

    /// <summary>Allocates a string for the engine, which frees it.</summary>
    public nint AllocateString(string value) => library.AllocateString(value);

    /// <summary>Rethrows whatever stopped the operation, most specific cause first.</summary>
    public void ThrowIfStopped()
    {
        _error?.Throw();
        cancellationToken.ThrowIfCancellationRequested();
        if (PasswordRequested && password is null)
        {
            throw new ArchivePasswordException(wasProvided: false);
        }
    }
}

[GeneratedComClass]
internal sealed unsafe partial class InStreamAdapter(Stream stream) : IInStream
{
    /// <summary>Set for the duration of an operation, so its cancellation and errors are seen here.</summary>
    public OperationContext? Context
    {
        get;
        set
        {
            field = value;
            if (stream is ICancellableStream slow)
            {
                slow.CancellationToken = value?.CancellationToken ?? CancellationToken.None;
            }
        }
    }

    public int Read(byte* data, uint size, uint* processedSize)
    {
        int read = 0;
        int hr = Run(() => read = stream.Read(new Span<byte>(data, (int)Math.Min(size, int.MaxValue))));
        if (processedSize != null)
        {
            *processedSize = (uint)read;
        }

        return hr;
    }

    public int Seek(long offset, uint seekOrigin, ulong* newPosition)
    {
        long position = 0;
        int hr = Run(() => position = stream.Seek(offset, (SeekOrigin)seekOrigin));
        if (newPosition != null)
        {
            *newPosition = (ulong)position;
        }

        return hr;
    }

    private int Run(Action body)
    {
        if (Context is { } context)
        {
            return context.Run(body);
        }

        try
        {
            body();
            return HResult.Ok;
        }
        catch (Exception)
        {
            return HResult.Fail;
        }
    }
}

[GeneratedComClass]
internal sealed unsafe partial class OutStreamAdapter(OperationContext context, Stream stream) : ISequentialOutStream
{
    private ulong _written;

    /// <summary>Bytes written so far. Can be read from any thread.</summary>
    public ulong Written => Interlocked.Read(ref _written);

    public int Write(byte* data, uint size, uint* processedSize)
    {
        uint count = Math.Min(size, int.MaxValue);
        int hr = context.Run(() => stream.Write(new ReadOnlySpan<byte>(data, (int)count)));
        if (processedSize != null)
        {
            *processedSize = hr == HResult.Ok ? count : 0;
        }

        Interlocked.Add(ref _written, hr == HResult.Ok ? count : 0);
        return hr;
    }
}

[GeneratedComClass]
internal sealed unsafe partial class SeekableOutStreamAdapter(OperationContext context, Stream stream) : IOutStream
{
    private readonly OutStreamAdapter _writer = new(context, stream);

    public int Write(byte* data, uint size, uint* processedSize) => _writer.Write(data, size, processedSize);

    public int Seek(long offset, uint seekOrigin, ulong* newPosition)
    {
        long position = 0;
        int hr = context.Run(() => position = stream.Seek(offset, (SeekOrigin)seekOrigin));
        if (newPosition != null)
        {
            *newPosition = (ulong)position;
        }

        return hr;
    }

    public int SetSize(ulong newSize) => context.Run(() => stream.SetLength((long)newSize));
}

[GeneratedComClass]
internal sealed unsafe partial class OpenCallback(OperationContext context, Volumes volumes)
    : IArchiveOpenCallback, IArchiveOpenVolumeCallback, ICryptoGetTextPassword
{
    public int SetTotal(ulong* files, ulong* bytes) => SetCompleted(files, bytes);

    public int SetCompleted(ulong* files, ulong* bytes) => context.IsCancelled ? HResult.Abort : HResult.Ok;

    /// <summary>Tells the engine the name of the first part, from which it derives the others.</summary>
    public int GetProperty(PropId propId, PropVariant* value) => context.Run(() =>
    {
        if (propId == PropId.Name)
        {
            PropVariant.SetString(value, context.AllocateString(volumes.FirstName));
        }
    });

    public int GetStream(nint name, out IInStream? inStream)
    {
        IInStream? result = null;
        int hr = context.Run(() => result = volumes.Open(NativeString.ReadTerminated(name)));
        inStream = result;
        return hr == HResult.Ok && result is null ? HResult.False : hr;
    }

    public int CryptoGetTextPassword(nint* password) => context.GetPassword(password);
}