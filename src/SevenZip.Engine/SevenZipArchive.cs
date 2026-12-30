using SevenZip.Engine.Interop;

namespace SevenZip.Engine;

/// <summary>
/// An open archive. Calls block until done, so run them off the UI thread. The engine allows one
/// call at a time per archive; concurrent calls wait for each other.
/// </summary>
public sealed unsafe class SevenZipArchive : IDisposable
{
    // How far into the file a handler may look for the archive start. Same value as 7-Zip's own client sample.
    private const ulong MaxStartScan = 1 << 23;

    private const uint AllItems = uint.MaxValue;
    private const uint UnixExtensionFlag = 0x8000;
    private const uint UnixTypeMask = 0xF000;
    private const uint UnixTypeLink = 0xA000;
    private const uint WindowsReparsePoint = 0x400;

    private readonly Lock _lock = new();
    private readonly SevenZipLibrary _library;
    private readonly Volumes _volumes;
    private readonly IInArchive _archive;
    private readonly bool _namesEncrypted;
    private readonly (long Length, DateTime Modified) _fileState;
    private bool _disposed;

    private SevenZipArchive(SevenZipLibrary library, string path, ArchiveFormat format, Volumes volumes,
        IInArchive archive, string? password, bool namesEncrypted)
    {
        _library = library;
        _volumes = volumes;
        _archive = archive;
        FilePath = path;
        Format = format;
        Password = password;
        _namesEncrypted = namesEncrypted;
        _fileState = ReadFileState(path);
        Entries = ReadEntries();
        FileSize = volumes.TotalLength;
        HasErrors = (ReadArchiveProperty(PropId.ErrorFlags, v => v.AsUInt64()) ?? 0) != 0;
        CanEdit = format.CanEdit && !HasErrors && !volumes.AreSeveral && !volumes.IsJoined
            && ReadArchiveProperty(PropId.ReadOnly, v => v.AsBool()) != true
            && (ReadArchiveProperty(PropId.Offset, v => v.AsUInt64()) ?? 0) == 0
            && !HasForeignTail(ReadArchiveProperty(PropId.PhySize, v => v.AsUInt64()));
    }

    /// <summary>Full path of the archive file; for a split archive, of its first part.</summary>
    public string FilePath { get; }

    /// <summary>Size of the archive on disk; for a split archive, of all parts together.</summary>
    public long FileSize { get; }

    /// <summary>The detected format.</summary>
    public ArchiveFormat Format { get; }

    /// <summary>All items in the archive, ordered by index.</summary>
    public IReadOnlyList<ArchiveEntry> Entries { get; }

    /// <summary>True if the archive opened but is damaged, for example cut short.</summary>
    public bool HasErrors { get; }

    /// <summary>True once the archive is closed, by <see cref="Dispose"/> or by an update that replaced the file.</summary>
    public bool IsClosed => _disposed;

    /// <summary>
    /// True if <see cref="Update"/> works on this archive. False for other formats, damaged files, and files
    /// with extra data around the archive (such as self-extractors), which a rewrite would lose.
    /// </summary>
    public bool CanEdit { get; }

    /// <summary>True if any item, or the list of names, is encrypted. Added items are then encrypted too.</summary>
    public bool IsEncrypted => _namesEncrypted || Entries.Any(e => e.IsEncrypted);

    /// <summary>Password used for encrypted items. Set it before extracting or testing.</summary>
    public string? Password { get; set; }

    /// <summary>
    /// For a later part of a split archive, returns the first part if it is there. Any other path is returned as it is.
    /// </summary>
    /// <param name="path">Full path of a file.</param>
    public static string FindFirstPart(string path) => Volumes.FindFirst(path);

    /// <summary>Extracts items into a folder, which is created if needed.</summary>
    /// <remarks>
    /// Problems with single items are listed in the result. Items with unsafe paths and all links are never written.
    /// If the archive is marked as downloaded, so is what comes out of it; see <see cref="DownloadMark"/>.
    /// </remarks>
    /// <param name="destination">Target folder.</param>
    /// <param name="entries">Items to extract, or null for all of them.</param>
    /// <param name="overwrite">What to do with existing files.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run. Files already finished stay on disk.</param>
    /// <exception cref="ArchivePasswordException">An item is encrypted and <see cref="Password"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    public OperationSummary Extract(string destination, IEnumerable<ArchiveEntry>? entries = null,
        OverwriteMode overwrite = OverwriteMode.Skip, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        Extract(destination, new ExtractOptions { Overwrite = overwrite }, entries, progress, cancellationToken);

    /// <summary>Extracts items into a folder, which is created if needed, with control over the folders inside it.</summary>
    /// <param name="destination">Target folder.</param>
    /// <param name="options">Folders and existing files.</param>
    /// <param name="entries">Items to extract, or null for all of them.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run. Files already finished stay on disk.</param>
    /// <exception cref="ArchivePasswordException">An item is encrypted and <see cref="Password"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled, also from <see cref="ExtractOptions.Ask"/>.</exception>
    public OperationSummary Extract(string destination, ExtractOptions options, IEnumerable<ArchiveEntry>? entries = null,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        destination = Path.GetFullPath(destination);
        DownloadMark.CreateDirectory(destination, DownloadMark.Read(FilePath));
        return Run(destination, entries, options, progress, cancellationToken);
    }

    /// <summary>Unpacks items without writing them, to check that the data is intact.</summary>
    /// <param name="entries">Items to test, or null for all of them.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="ArchivePasswordException">An item is encrypted and <see cref="Password"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    public OperationSummary Test(IEnumerable<ArchiveEntry>? entries = null,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Run(null, entries, new ExtractOptions(), progress, cancellationToken);

    /// <summary>
    /// Adds, renames and deletes items. The archive is rewritten to a temporary file, checked, and only then
    /// replaces the original, which stays untouched if anything goes wrong.
    /// </summary>
    /// <remarks>If the summary says <see cref="OperationSummary.ArchiveReplaced"/>, this object is closed: open the file again.</remarks>
    /// <param name="edit">The changes.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run and keeps the original.</param>
    /// <exception cref="ArchivePasswordException">The archive is encrypted and <see cref="Password"/> is missing or wrong.</exception>
    /// <exception cref="SevenZipException">The archive cannot be edited, a new name is taken, or the engine failed.</exception>
    public OperationSummary Update(ArchiveEdit edit, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!CanEdit)
            {
                throw new SevenZipException("This archive cannot be edited.");
            }

            UpdatePlan plan = UpdatePlan.Create(Entries, edit);
            if (!plan.HasChanges)
            {
                return new OperationSummary(0, plan.Issues);
            }

            if (ReadFileState(FilePath) != _fileState)
            {
                throw new SevenZipException("The archive was changed by another program. Open it again first.");
            }

            VerifyPassword(cancellationToken);
            return ArchiveWriter.Update(_library, this, _archive, plan, _namesEncrypted, SetReadContext, progress, cancellationToken);
        }
    }

    /// <summary>Closes the archive. Waits for a running operation; cancel it first to return quickly.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _archive.Close();
            SevenZipLibrary.Release(_archive);
            _volumes.Dispose();
        }
    }

    internal static SevenZipArchive Open(SevenZipLibrary library, string path, string? password,
        CancellationToken cancellationToken)
    {
        path = Volumes.FindFirst(Path.GetFullPath(path));

        // Parts of a cut archive are read as one. If they are something else, the engine's own Split format shows what.
        if (SplitFile.WholePath(path) is { } whole
            && TryFormats(library, path, new Volumes(whole, SplitFile.FindParts(whole)), password, cancellationToken) is { } joined)
        {
            return joined;
        }

        return TryFormats(library, path, new Volumes(path), password, cancellationToken) ?? throw new UnsupportedArchiveException(path);
    }

    /// <summary>Tries every format that may fit. Closes the files if none does.</summary>
    private static SevenZipArchive? TryFormats(SevenZipLibrary library, string path, Volumes volumes, string? password,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (ArchiveFormat format in FindCandidates(library, volumes.FirstName, volumes.First))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (TryOpen(library, path, format, volumes, password, cancellationToken) is { } archive)
                {
                    return archive;
                }
            }

            volumes.Dispose();
            return null;
        }
        catch
        {
            volumes.Dispose();
            throw;
        }
    }

    private static List<ArchiveFormat> FindCandidates(SevenZipLibrary library, string path, Stream stream) =>
        library.Formats
            .Select(format => (Format: format,
                Score: (format.MatchesSignature(stream) ? 2 : 0) + (format.MatchesExtension(path) ? 1 : 0)))
            .Where(c => c.Score > 0)
            .OrderByDescending(c => c.Score)
            .Select(c => c.Format)
            .ToList();

    private static SevenZipArchive? TryOpen(SevenZipLibrary library, string path, ArchiveFormat format,
        Volumes volumes, string? password, CancellationToken cancellationToken)
    {
        var context = new OperationContext(library, password, cancellationToken);
        volumes.Context = context;
        IInArchive native = library.CreateHandler<IInArchive>(format);
        bool opened = false;
        try
        {
            volumes.First.Position = 0;
            ulong maxStart = MaxStartScan;
            int hr = native.Open(volumes.FirstAdapter, &maxStart, new OpenCallback(context, volumes));
            if (hr != HResult.Ok)
            {
                context.ThrowIfStopped();
                return context.PasswordRequested ? throw new ArchivePasswordException(wasProvided: true) : null;
            }

            var archive = new SevenZipArchive(library, path, format, volumes, native, password, context.PasswordRequested);
            volumes.Context = null;
            opened = true;
            return archive;
        }
        finally
        {
            if (!opened)
            {
                native.Close();
                SevenZipLibrary.Release(native);
                volumes.CloseOthers();
            }
        }
    }

    private OperationSummary Run(string? destination, IEnumerable<ArchiveEntry>? entries, ExtractOptions options,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        // The engine requires ascending indices.
        uint[]? indices = entries?.Select(e => (uint)e.Index).Distinct().Order().ToArray();
        if (indices is { Length: > 0 } && indices[^1] >= Entries.Count)
        {
            throw new ArgumentException("An entry does not belong to this archive.", nameof(entries));
        }

        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (indices is { Length: 0 })
            {
                return new OperationSummary(0, []);
            }

            var context = new OperationContext(_library, Password, cancellationToken);
            using var callback = new ExtractCallback(context, Entries, destination, options,
                destination is null ? null : DownloadMark.Read(FilePath), progress);
            _volumes.Context = context;
            try
            {
                int hr;
                fixed (uint* pointer = indices)
                {
                    hr = _archive.Extract(pointer, indices is null ? AllItems : (uint)indices.Length,
                        destination is null ? 1 : 0, callback);
                }

                context.ThrowIfStopped();
                return hr == HResult.Ok ? callback.Summary : throw new SevenZipException("The operation failed", hr);
            }
            finally
            {
                _volumes.Context = null;
            }
        }
    }

    private void SetReadContext(OperationContext? context) => _volumes.Context = context;

    /// <summary>Checks the password on the smallest item, so new items are never encrypted with a mistyped one.</summary>
    private void VerifyPassword(CancellationToken cancellationToken)
    {
        if (!IsEncrypted)
        {
            return;
        }

        if (Password is null)
        {
            throw new ArchivePasswordException(wasProvided: false);
        }

        ArchiveEntry? probe = Entries.Where(e => e is { IsEncrypted: true, IsDirectory: false } && e.Size is null or > 0).MinBy(e => e.Size);
        if (probe is not null && !Test([probe], cancellationToken: cancellationToken).IsSuccess)
        {
            throw new ArchivePasswordException(wasProvided: true);
        }
    }

    private static (long, DateTime) ReadFileState(string path)
    {
        var info = new FileInfo(path);
        return (info.Exists ? info.Length : -1, info.LastWriteTimeUtc);
    }

    /// <summary>True if something other than zero padding follows the archive.</summary>
    private bool HasForeignTail(ulong? archiveSize)
    {
        const long maxPadding = 1 << 20;
        if (archiveSize is not { } size || size >= (ulong)_volumes.First.Length)
        {
            return false;
        }

        long tail = _volumes.First.Length - (long)size;
        if (tail > maxPadding)
        {
            return true;
        }

        var buffer = new byte[tail];
        _volumes.First.Position = (long)size;
        _volumes.First.ReadExactly(buffer);
        return buffer.AsSpan().ContainsAnyExcept((byte)0);
    }

    private T ReadArchiveProperty<T>(PropId id, Func<PropVariant, T> convert) =>
        Read(p => _archive.GetArchiveProperty(id, (PropVariant*)p), convert);

    private List<ArchiveEntry> ReadEntries()
    {
        uint count;
        int hr = _archive.GetNumberOfItems(&count);
        if (hr != HResult.Ok)
        {
            throw new SevenZipException("Cannot list the archive", hr);
        }

        var entries = new List<ArchiveEntry>(checked((int)count));
        for (uint i = 0; i < count; i++)
        {
            entries.Add(ReadEntry(i));
        }

        return entries;
    }

    private ArchiveEntry ReadEntry(uint index)
    {
        T Get<T>(PropId id, Func<PropVariant, T> convert) =>
            Read(p => _archive.GetProperty(index, id, (PropVariant*)p), convert);

        uint attributes = (uint)(Get(PropId.Attrib, v => v.AsUInt64()) ?? 0);
        uint? unixMode = (uint?)Get(PropId.PosixAttrib, v => v.AsUInt64())
            ?? ((attributes & UnixExtensionFlag) != 0 ? attributes >> 16 : null);
        bool isLink = (unixMode & UnixTypeMask) == UnixTypeLink
            || (attributes & WindowsReparsePoint) != 0
            || !string.IsNullOrEmpty(Get(PropId.SymLink, v => v.AsString()))
            || !string.IsNullOrEmpty(Get(PropId.HardLink, v => v.AsString()));

        // Single-file formats such as xz store no name.
        string path = Get(PropId.Path, v => v.AsString()) is { Length: > 0 } stored ? stored : DefaultName();

        return new ArchiveEntry(
            (int)index,
            path,
            Get(PropId.IsDir, v => v.AsBool()) ?? false,
            (long?)Get(PropId.Size, v => v.AsUInt64()),
            (long?)Get(PropId.PackSize, v => v.AsUInt64()),
            Get(PropId.MTime, v => v.AsDateTimeUtc()),
            Get(PropId.Encrypted, v => v.AsBool()) ?? false,
            (uint?)Get(PropId.Crc, v => v.AsUInt64()),
            Get(PropId.Method, v => v.AsString()),
            isLink,
            (UnixFileMode?)(unixMode & 0xFFF))
        {
            IsSpecial = (Get(PropId.IsAltStream, v => v.AsBool()) ?? false) || (Get(PropId.IsAnti, v => v.AsBool()) ?? false),
        };
    }

    private string DefaultName()
    {
        string name = Path.GetFileNameWithoutExtension(_volumes.FirstName);
        bool isCompressedTar = Path.GetExtension(_volumes.FirstName).ToLowerInvariant() is ".tgz" or ".txz" or ".tbz" or ".tbz2" or ".tzst";
        return isCompressedTar ? name + ".tar" : name;
    }

    private T Read<T>(Func<nint, int> getProperty, Func<PropVariant, T> convert)
    {
        PropVariant value = default;
        int hr = getProperty((nint)(&value));
        try
        {
            return hr == HResult.Ok ? convert(value) : throw new SevenZipException("Cannot read archive details", hr);
        }
        finally
        {
            _library.Clear(&value);
        }
    }
}