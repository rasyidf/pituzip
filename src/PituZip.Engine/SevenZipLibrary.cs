using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

using PituZip.Engine.Interop;

namespace PituZip.Engine;

/// <summary>The native 7-Zip engine. Load it once and keep it for the life of the app.</summary>
public sealed unsafe class SevenZipLibrary
{
    private static readonly StrategyBasedComWrappers Wrappers = new();

    private readonly delegate* unmanaged<Guid*, Guid*, nint*, int> _createObject;
    private readonly delegate* unmanaged<uint, uint, PropVariant*, int> _getHandlerProperty;
    private readonly delegate* unmanaged<PropVariant*, int> _variantClear;
    private readonly delegate* unmanaged<byte*, uint, nint> _sysAllocStringLen;
    private readonly delegate* unmanaged<nint, void> _sysFreeString;

    private SevenZipLibrary(nint handle)
    {
        _createObject = (delegate* unmanaged<Guid*, Guid*, nint*, int>)NativeLibrary.GetExport(handle, "CreateObject");
        _getHandlerProperty =
            (delegate* unmanaged<uint, uint, PropVariant*, int>)NativeLibrary.GetExport(handle, "GetHandlerProperty2");

        // Off Windows the engine carries its own copies of the OLE string helpers.
        nint ole = OperatingSystem.IsWindows() ? NativeLibrary.Load("oleaut32.dll") : handle;
        _variantClear = (delegate* unmanaged<PropVariant*, int>)NativeLibrary.GetExport(ole, "VariantClear");
        _sysAllocStringLen = (delegate* unmanaged<byte*, uint, nint>)NativeLibrary.GetExport(ole, "SysAllocStringLen");
        _sysFreeString = (delegate* unmanaged<nint, void>)NativeLibrary.GetExport(ole, "SysFreeString");

        Formats = ReadFormats((delegate* unmanaged<uint*, int>)NativeLibrary.GetExport(handle, "GetNumberOfFormats"));
    }

    /// <summary>All formats the engine can open.</summary>
    public IReadOnlyList<ArchiveFormat> Formats { get; }

    /// <summary>Loads the engine from <paramref name="path"/>, or from the app folder when it is null.</summary>
    /// <exception cref="SevenZipException">The library is missing or cannot be loaded.</exception>
    public static SevenZipLibrary Load(string? path = null)
    {
        path ??= Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "7z.dll" : "7z.so");
        if (!File.Exists(path))
        {
            throw new SevenZipException($"7-Zip engine not found at '{path}'. Run scripts/build-engine.sh (build-engine.ps1 on Windows), then rebuild.");
        }

        try
        {
            return new SevenZipLibrary(NativeLibrary.Load(path));
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            throw new SevenZipException($"Cannot load the 7-Zip engine at '{path}': {e.Message}");
        }
    }

    /// <summary>Opens an archive for reading. The format is detected from its content, then its extension.</summary>
    /// <remarks>Any part of a split archive can be given; the others are found beside it.</remarks>
    /// <exception cref="UnsupportedArchiveException">No format accepts the file.</exception>
    /// <exception cref="ArchivePasswordException">The file list is encrypted and the password is missing or wrong.</exception>
    public SevenZipArchive Open(string path, string? password = null, CancellationToken cancellationToken = default) =>
        SevenZipArchive.Open(this, path, password, cancellationToken);

    /// <summary>Opens an archive that is not a file on disk. It can only be read, and cannot consist of several parts.</summary>
    /// <remarks>
    /// The archive reads the stream from one thread at a time, also after this method is done, and closes it at the end. If this
    /// method fails, the stream stays open, for example to try again with a password. What the stream throws is passed on.
    /// </remarks>
    /// <param name="stream">The whole archive, from its first byte. Has to support seeking.</param>
    /// <param name="name">A file name for it. Its extension helps to find the format.</param>
    /// <param name="isDownloaded">True if it comes from the internet. What is extracted is then marked; see <see cref="DownloadMark"/>.</param>
    /// <param name="password">Password, if it is known.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <exception cref="UnsupportedArchiveException">No format accepts the stream.</exception>
    /// <exception cref="ArchivePasswordException">The file list is encrypted and the password is missing or wrong.</exception>
    public SevenZipArchive Open(Stream stream, string name, bool isDownloaded, string? password = null, CancellationToken cancellationToken = default) =>
        SevenZipArchive.Open(this, stream, name, isDownloaded, password, cancellationToken);

    /// <summary>Creates a new archive. The file appears at <paramref name="path"/> only once it is complete.</summary>
    /// <param name="path">Where to write the archive.</param>
    /// <param name="items">What to put in it; see <see cref="SourceScan"/>.</param>
    /// <param name="options">Format, compression and password.</param>
    /// <param name="overwrite">Replace an existing file at <paramref name="path"/>.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run and leaves nothing behind.</param>
    /// <exception cref="IOException">The file exists and <paramref name="overwrite"/> is false, or a disk error.</exception>
    public OperationSummary Create(string path, IReadOnlyList<SourceItem> items, CreateOptions options, bool overwrite = false,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        ArchiveWriter.Create(this, path, items, options, overwrite, progress, cancellationToken);

    internal T CreateHandler<T>(ArchiveFormat format) where T : class
    {
        Guid classId = format.ClassId;
        Guid interfaceId = typeof(T).GUID;
        nint pointer;
        int hr = _createObject(&classId, &interfaceId, &pointer);
        if (hr != HResult.Ok)
        {
            throw new SevenZipException($"Cannot create the {format.Name} handler", hr);
        }

        try
        {
            return (T)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance);
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    internal static void Release(object handler) => ((ComObject)handler).FinalRelease();

    internal nint AllocateString(string value) => NativeString.Allocate(value, _sysAllocStringLen);

    internal void FreeString(nint value) => _sysFreeString(value);

    internal void Clear(PropVariant* value) => _variantClear(value);

    private List<ArchiveFormat> ReadFormats(delegate* unmanaged<uint*, int> getNumberOfFormats)
    {
        uint count;
        int hr = getNumberOfFormats(&count);
        if (hr != HResult.Ok)
        {
            throw new SevenZipException("Cannot list the engine's formats", hr);
        }

        var formats = new List<ArchiveFormat>((int)count);
        for (uint i = 0; i < count; i++)
        {
            byte[] single = ReadHandlerProperty(i, 6, v => v.AsBytes()) ?? [];
            formats.Add(new ArchiveFormat(
                new Guid(ReadHandlerProperty(i, 1, v => v.AsBytes())!),
                ReadHandlerProperty(i, 0, v => v.AsString()) ?? string.Empty,
                (ReadHandlerProperty(i, 2, v => v.AsString()) ?? string.Empty)
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries),
                ReadHandlerProperty(i, 4, v => v.AsBool()) ?? false,
                single.Length > 0
                    ? [single]
                    : ArchiveFormat.ParseMultiSignature(ReadHandlerProperty(i, 7, v => v.AsBytes())),
                (uint)(ReadHandlerProperty(i, 8, v => v.AsUInt64()) ?? 0)));
        }

        return formats;
    }

    // Property ids are NArchive::NHandlerPropID in IArchive.h.
    private T ReadHandlerProperty<T>(uint format, uint property, Func<PropVariant, T> convert)
    {
        PropVariant value = default;
        int hr = _getHandlerProperty(format, property, &value);
        try
        {
            return hr == HResult.Ok ? convert(value) : throw new SevenZipException("Cannot read format details", hr);
        }
        finally
        {
            Clear(&value);
        }
    }
}