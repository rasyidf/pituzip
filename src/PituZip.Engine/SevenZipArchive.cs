using System.Buffers.Binary;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Unicode;

using PituZip.Engine.Interop;

namespace PituZip.Engine;

/// <summary>
/// An open archive. Calls block until done, so run them off the UI thread. The engine allows one
/// call at a time per archive; concurrent calls wait for each other.
/// </summary>
public sealed unsafe class SevenZipArchive : IDisposable
{
    // Formats that hold one file. If that is a tar archive, the user wants to see what is in it.
    private static readonly string[] SingleFileFormats = ["gzip", "bzip2", "xz", "zstd", "lzma", "Z"];

    // What self-extracting files have behind the program, the most likely first.
    private static readonly string[] FormatsBehindPrograms = ["7z", "zip", "Rar5", "Rar"];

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
    private string? _streamMark;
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
        _fileState = volumes.IsStream ? default : ReadFileState(path);
        Entries = ReadEntries();
        FileSize = volumes.TotalLength;
        Comment = ReadComment();
        HasErrors = (ReadArchiveProperty(PropId.ErrorFlags, v => v.AsUInt64()) ?? 0) != 0;
        IsSolid = ReadArchiveProperty(PropId.Solid, v => v.AsBool()) ?? false;
        long start = (long)(ReadArchiveProperty(PropId.Offset, v => v.AsUInt64()) ?? 0);

        // Some zip files behind a program count their offsets from the start of the program.
        ArchiveStart = start > 0 ? start : (long)(ReadArchiveProperty(PropId.EmbeddedStubSize, v => v.AsUInt64()) ?? 0);
        IsBehindProgram = ArchiveStart > 0 && IsProgram(volumes.First);
        CanEdit = format.CanEdit && !volumes.IsStream && !HasErrors && !volumes.AreSeveral && !volumes.IsJoined
            && ReadArchiveProperty(PropId.ReadOnly, v => v.AsBool()) != true
            && start == 0 && !IsBehindProgram
            && !HasForeignTail(ReadArchiveProperty(PropId.PhySize, v => v.AsUInt64()));
    }

    /// <summary>True if the archive was opened from a stream, and is no file on disk.</summary>
    public bool IsStream => _volumes.IsStream;

    /// <summary>
    /// Full path of the archive file; for a split archive, of its first part. Only a name if <see cref="IsStream"/>.
    /// </summary>
    public string FilePath { get; }

    /// <summary>All files on disk that belong to the archive: one, or every part of a split archive. None if <see cref="IsStream"/>.</summary>
    public IReadOnlyList<string> FilePaths => _volumes.Paths;

    /// <summary>Size of the archive on disk; for a split archive, of all parts together.</summary>
    public long FileSize { get; }

    /// <summary>The detected format.</summary>
    public ArchiveFormat Format { get; }

    /// <summary>The comment stored in the archive, or null. Some formats, such as zip and rar, can have one.</summary>
    public string? Comment { get; }

    /// <summary>All items in the archive, ordered by index.</summary>
    public IReadOnlyList<ArchiveEntry> Entries { get; }

    /// <summary>
    /// True if items are compressed together, so that one of them may need most of the archive to be read. Known without
    /// reading any item.
    /// </summary>
    public bool IsSolid { get; }

    /// <summary>Where the archive starts in the file. In a self-extracting file, there is a program before it.</summary>
    public long ArchiveStart { get; }

    /// <summary>True if this is a self-extracting file: a Windows program with the archive behind it. That program is never started here.</summary>
    public bool IsBehindProgram { get; }

    /// <summary>The tar archive in a compressed file such as a tar.gz, if that is all there is in this one, or null.</summary>
    public ArchiveEntry? TarInside => Entries is [{ IsDirectory: false } entry] && SingleFileFormats.Contains(Format.Name)
        && entry.Path.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) ? entry : null;

    /// <summary>True if the archive opened but is damaged, for example cut short.</summary>
    public bool HasErrors { get; }

    /// <summary>True once the archive is closed, by <see cref="Dispose"/> or by an update that replaced the file.</summary>
    public bool IsClosed => _disposed;

    /// <summary>
    /// True if <see cref="Update"/> works on this archive. False for other formats, damaged files, and files
    /// with extra data around the archive (such as self-extractors), which a rewrite would lose.
    /// </summary>
    public bool CanEdit { get; }

    /// <summary>True if <see cref="SetComment"/> works on this archive.</summary>
    public bool CanSetComment => CanEdit && Format.Profile is { CanHaveComment: true };

    /// <summary>True if any item, or the list of names, is encrypted. Added items are then encrypted too.</summary>
    public bool IsEncrypted => _namesEncrypted || Entries.Any(e => e.IsEncrypted);

    /// <summary>True if the list of names is encrypted too.</summary>
    public bool HasEncryptedNames => _namesEncrypted;

    /// <summary>Password used for encrypted items. Set it before extracting or testing.</summary>
    public string? Password { get; set; }

    /// <summary>
    /// For a later part of a split archive, returns the first part if it is there. Any other path is returned as it is.
    /// </summary>
    /// <param name="path">Full path of a file.</param>
    public static string FindFirstPart(string path) => Volumes.FindFirst(path);

    /// <summary>Extracts items into a folder, which is created if needed.</summary>
    /// <remarks>
    /// Problems with single items are listed in the result. Items with unsafe paths, hard links, and
    /// symbolic links that lead out of the folder are never written.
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
        DownloadMark.CreateDirectory(destination, ReadDownloadMark());
        return Run(destination, entries, options, progress, cancellationToken);
    }

    /// <summary>
    /// Extracts what is left of a damaged archive into an empty folder: only files that are complete and pass their check.
    /// </summary>
    /// <remarks>A tar archive has no checksums for content, so changed bytes inside a file cannot be found there.</remarks>
    /// <param name="destination">An empty folder, or one that does not exist yet.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>How many items were saved, and those that were not. Files that the archive no longer lists are not known.</returns>
    /// <exception cref="ArchivePasswordException">The password is missing, or fits none of the encrypted files.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    public OperationSummary ExtractWhole(string destination, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        OperationSummary summary = Extract(destination, progress: progress, cancellationToken: cancellationToken);
        int encrypted = Entries.Count(e => e is { IsEncrypted: true, IsDirectory: false });
        if (encrypted > 0 && summary.Issues.Count(i => i.Status == EntryStatus.WrongPassword) >= encrypted)
        {
            throw new ArchivePasswordException(wasProvided: true);
        }

        // The password fits other files, so these are damaged.
        List<EntryIssue> issues = [.. summary.Issues.Select(i => i.Status == EntryStatus.WrongPassword ? i with { Status = EntryStatus.DataError } : i)];
        int succeeded = summary.SucceededCount;
        HashSet<ArchiveEntry> failed = new(issues.Select(i => i.Entry).OfType<ArchiveEntry>(), ReferenceEqualityComparer.Instance);
        foreach (ArchiveEntry entry in Entries.Where(e => !e.IsDirectory && !e.IsLink && e.Size is not null && !failed.Contains(e)))
        {
            // Without a checksum, the end of a file can be missing and nothing says so.
            if (SafePath.Split(entry.Path, OperatingSystem.IsWindows()) is { } segments
                && new FileInfo(Path.Combine([Path.GetFullPath(destination), .. segments])) is { Exists: true } file && file.Length < entry.Size)
            {
                file.Delete();
                succeeded--;
                issues.Add(new EntryIssue(entry.Path, EntryStatus.UnexpectedEnd, null, entry));
            }
        }

        return new OperationSummary(succeeded, issues);
    }

    /// <summary>
    /// Writes as much of a file as can still be unpacked, also if its check fails. What comes out can be wrong in any place.
    /// </summary>
    /// <param name="entry">The file.</param>
    /// <param name="path">Where to write it. Must not exist.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>True if the file is complete and passed its check.</returns>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    public bool ExtractRest(ArchiveEntry entry, string path, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Also there if the engine finds nothing at all to write.
        File.Create(path).Dispose();
        return Read([entry], _ => new FileStream(path, FileMode.Truncate, FileAccess.Write), progress, cancellationToken).IsSuccess;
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

    /// <summary>Gives the content of items to a reader, piece by piece and without writing it to the disk.</summary>
    /// <remarks>
    /// The content is only known to be intact once the result does not list the item. For zip archives, several threads may
    /// open and fill streams at the same time.
    /// </remarks>
    /// <param name="entries">Items to read, or null for all of them. Folders are left out.</param>
    /// <param name="open">Opens the stream that an item is written to. It is closed after that.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="ArchivePasswordException">An item is encrypted and <see cref="Password"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    public OperationSummary Read(IEnumerable<ArchiveEntry>? entries, Func<ArchiveEntry, Stream> open,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Run(null, entries, new ExtractOptions(), progress, cancellationToken, open);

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
                throw new SevenZipException(Tr.Get("errors.engine.notEditable"));
            }

            UpdatePlan plan = UpdatePlan.Create(Entries, edit);
            if (!plan.HasChanges)
            {
                return new OperationSummary(0, plan.Issues);
            }

            if (ReadFileState(FilePath) != _fileState)
            {
                throw new SevenZipException(Tr.Get("errors.engine.changedOutside"));
            }

            VerifyPassword(cancellationToken);
            return ArchiveWriter.Update(_library, this, _archive, plan, edit.Settings, _namesEncrypted, SetReadContext, progress, cancellationToken);
        }
    }

    /// <summary>
    /// Writes, replaces or removes the comment. Like <see cref="Update"/>, it works on a copy and closes this object at the end.
    /// </summary>
    /// <param name="comment">The new comment, or null or empty for none.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Stops the run and keeps the original.</param>
    /// <exception cref="SevenZipException">The archive cannot have a comment, or it is too long.</exception>
    public void SetComment(string? comment, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!CanSetComment)
            {
                throw new SevenZipException(Tr.Get("errors.engine.commentUnsupported", Format.Name));
            }

            if (ReadFileState(FilePath) != _fileState)
            {
                throw new SevenZipException(Tr.Get("errors.engine.changedOutside"));
            }

            ArchiveWriter.SetComment(_library, this, comment ?? string.Empty, progress, cancellationToken);
        }
    }

    /// <summary>Looks at the program before the archive, without starting it. Reads it again, and on Windows also checks its signature.</summary>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>What is known, or null if <see cref="IsBehindProgram"/> is false.</returns>
    public ProgramFacts? InspectProgram(CancellationToken cancellationToken = default)
    {
        if (!IsBehindProgram)
        {
            return null;
        }

        ProgramFacts facts;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _volumes.Context = new OperationContext(_library, Password, cancellationToken);
            try
            {
                facts = ProgramFacts.Read(_volumes.First, ArchiveStart, cancellationToken);
            }
            finally
            {
                _volumes.Context = null;
            }
        }

        // Reads the whole file, so others do not have to wait for it.
        return facts.Signature == SignatureState.Unchecked && !IsStream ? facts.CheckSignature(FilePath) : facts;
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
        if (SplitFile.WholePath(path) is { } whole)
        {
            if (TryFormats(library, path, new Volumes(whole, SplitFile.FindParts(whole)), password, cancellationToken) is { } joined)
            {
                return joined;
            }

            // The Split format would only join the parts, and nobody would notice that one is missing.
            if (StartsLikeArchive(library, path))
            {
                throw new UnsupportedArchiveException(path);
            }
        }

        return TryFormats(library, path, new Volumes(path), password, cancellationToken) ?? throw new UnsupportedArchiveException(path);
    }

    internal static SevenZipArchive Open(SevenZipLibrary library, Stream stream, string name, bool isDownloaded, string? password,
        CancellationToken cancellationToken)
    {
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("The stream has to support reading and seeking.", nameof(stream));
        }

        // The name can come from a server, and only the last part of it is of use.
        name = Path.GetFileName(name);
        var volumes = new Volumes(stream, name);
        SevenZipArchive archive = TryFormats(library, name, volumes, password, cancellationToken) ?? throw new UnsupportedArchiveException(name);
        volumes.OwnsFirst = true;
        archive._streamMark = isDownloaded ? DownloadMark.New() : null;
        return archive;
    }

    /// <summary>Tries every format that may fit. Closes the files if none does.</summary>
    private static SevenZipArchive? TryFormats(SevenZipLibrary library, string path, Volumes volumes, string? password,
        CancellationToken cancellationToken)
    {
        try
        {
            // Looking for the format reads too.
            volumes.Context = new OperationContext(library, password, cancellationToken);
            foreach (ArchiveFormat format in FindCandidates(library, volumes.FirstName, volumes.First))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (TryOpen(library, path, format, volumes, password, cancellationToken) is { } archive)
                {
                    return archive;
                }
            }

            volumes.Context = null;
            volumes.Dispose();
            return null;
        }
        catch
        {
            volumes.Context = null;
            volumes.Dispose();
            throw;
        }
    }

    /// <summary>True if a file starts with the signature of a format. Short signatures do not count, as other files can have them by chance.</summary>
    private static bool StartsLikeArchive(SevenZipLibrary library, string path)
    {
        using FileStream file = File.OpenRead(path);
        return library.Formats.Any(f => f.Signatures.Any(s => s.Length >= 4) && f.MatchesSignature(file));
    }

    private static List<ArchiveFormat> FindCandidates(SevenZipLibrary library, string path, Stream stream)
    {
        List<ArchiveFormat> candidates = [.. library.Formats
            .Select(format => (Format: format,
                Score: (format.MatchesSignature(stream) ? 2 : 0) + (format.MatchesExtension(path) ? 1 : 0)))
            .Where(c => c.Score > 0)
            .OrderByDescending(c => c.Score)
            .Select(c => c.Format)];

        // The archive in a self-extracting file is of more use than the parts of the program before it.
        if (IsProgram(stream))
        {
            candidates.InsertRange(0, FormatsBehindPrograms
                .Select(name => library.Formats.FirstOrDefault(f => f.Name == name)).OfType<ArchiveFormat>().Except(candidates));
        }

        return candidates;
    }

    private static bool IsProgram(Stream stream)
    {
        Span<byte> start = stackalloc byte[2];
        stream.Position = 0;
        return stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual("MZ"u8);
    }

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

            // Programs can also have small archives among their own data. Those are not what the user wants to see.
            if (archive.IsBehindProgram && format.Name != "7z" && archive.ArchiveStart < ProgramFacts.FindEnd(volumes.First))
            {
                return null;
            }

            if (volumes.IsStream)
            {
                // A lost connection can look like a damaged archive to the engine.
                context.ThrowIfStopped();
            }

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
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken, Func<ArchiveEntry, Stream>? reader = null)
    {
        // The engine requires ascending indices.
        uint[]? indices = entries?.Select(e => (uint)e.Index).Distinct().Order().ToArray();
        if (indices is { Length: > 0 } && indices[^1] >= Entries.Count)
        {
            throw new ArgumentException(Tr.Get("errors.engine.foreignEntry"), nameof(entries));
        }

        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (indices is { Length: 0 })
            {
                return new OperationSummary(0, []);
            }

            var placement = new ExtractPlacement(Entries, destination, options);
            ArchiveEntry[] items = indices is null ? [.. Entries] : [.. indices.Select(i => Entries[(int)i])];
            IReadOnlyList<ArchiveEntry>[] shares = ExtractShares.Divide(items, Format, Password is not null, destination, options, placement);
            string? downloadMark = destination is null ? null : ReadDownloadMark();
            PendingLinks? links = destination is null ? null : new PendingLinks(destination, options);
            OperationSummary summary;
            if (shares.Length > 1 && TryOpenCopies(shares.Length - 1, cancellationToken) is { } copies)
            {
                try
                {
                    summary = RunShares(shares, copies, destination, options, placement, links, downloadMark, reader, progress, cancellationToken);
                }
                finally
                {
                    copies.ForEach(c => c.Dispose());
                }
            }
            else
            {
                summary = RunOne(_archive, _volumes, indices, destination, options, placement, links, downloadMark, reader, progress, cancellationToken);
            }

            return links?.Create(summary, cancellationToken) ?? summary;
        }
    }

    /// <summary>Extracts each share on a thread of its own: the first with this archive, the others with a copy.</summary>
    private OperationSummary RunShares(IReadOnlyList<ArchiveEntry>[] shares, List<Copy> copies, string? destination, ExtractOptions options,
        ExtractPlacement placement, PendingLinks? links, string? downloadMark, Func<ArchiveEntry, Stream>? reader, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ulong total = shares.SelectMany(s => s).Aggregate(0ul, (sum, e) => unchecked(sum + (ulong)(e.Size ?? 0)));
        SharedProgress? shared = progress is null ? null : new SharedProgress(progress, total);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ExceptionDispatchInfo? error = null;
        var summaries = new OperationSummary[shares.Length];

        // Not from the thread pool: they block, and the app needs the pool in the meantime.
        Task[] others = [.. copies.Select((copy, i) => Task.Factory.StartNew(() => RunShare(i + 1, copy.Archive, copy.Volumes),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];
        RunShare(0, _archive, _volumes);
        Task.WaitAll(others, CancellationToken.None);

        if (error?.SourceException is not OperationCanceledException)
        {
            error?.Throw();
        }

        cancellationToken.ThrowIfCancellationRequested();
        error?.Throw();
        return new OperationSummary(summaries.Sum(s => s.SucceededCount),
            [.. summaries.SelectMany(s => s.Issues).OrderBy(i => i.Entry!.Index)]);

        void RunShare(int number, IInArchive archive, Volumes volumes)
        {
            try
            {
                // The engine requires ascending indices.
                uint[] indices = [.. shares[number].Select(e => (uint)e.Index).Order()];
                using SharedProgress.Part? part = shared?.AddPart();
                summaries[number] = RunOne(archive, volumes, indices, destination, options, placement, links, downloadMark, reader, part, stop.Token);
            }
            catch (Exception e)
            {
                // Only the first counts. The others stop because of it.
                Interlocked.CompareExchange(ref error, ExceptionDispatchInfo.Capture(e), null);
                stop.Cancel();
            }
        }
    }

    private OperationSummary RunOne(IInArchive archive, Volumes volumes, uint[]? indices, string? destination, ExtractOptions options,
        ExtractPlacement placement, PendingLinks? links, string? downloadMark, Func<ArchiveEntry, Stream>? reader, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var context = new OperationContext(_library, Password, cancellationToken);
        using var callback = new ExtractCallback(context, Entries, destination, options, placement, links, downloadMark, reader, progress);
        volumes.Context = context;
        try
        {
            int hr;
            fixed (uint* pointer = indices)
            {
                hr = archive.Extract(pointer, indices is null ? AllItems : (uint)indices.Length, destination is null ? 1 : 0, callback);
            }

            context.ThrowIfStopped();
            return hr == HResult.Ok ? callback.Summary : throw new SevenZipException(Tr.Get("errors.engine.operationFailed"), hr);
        }
        finally
        {
            volumes.Context = null;
        }
    }

    /// <summary>
    /// Opens the same file again, for other threads. Returns null if that is not possible; then this archive can still do the
    /// work alone.
    /// </summary>
    private List<Copy>? TryOpenCopies(int count, CancellationToken cancellationToken)
    {
        if (_volumes.IsStream || _volumes.IsJoined || _volumes.AreSeveral)
        {
            return null;
        }

        var copies = new List<Copy>();
        bool complete = false;
        try
        {
            while (copies.Count < count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Copy.TryOpen(_library, Format, FilePath, Entries.Count, cancellationToken) is not { } copy)
                {
                    return null;
                }

                copies.Add(copy);
            }

            // A file that was replaced has other items at the same numbers. The one that is open is still the old one.
            complete = ReadFileState(FilePath) == _fileState;
            return complete ? copies : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SevenZipException)
        {
            return null;
        }
        finally
        {
            if (!complete)
            {
                copies.ForEach(c => c.Dispose());
            }
        }
    }

    private string? ReadDownloadMark() => IsStream ? _streamMark : DownloadMark.Read(FilePath);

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

    private string? ReadComment()
    {
        if (ReadArchiveProperty(PropId.Comment, v => v.AsString()) is not { Length: > 0 } comment)
        {
            return null;
        }

        // A zip file does not say how its comment is encoded. The engine assumes an old code page, but most are UTF-8 today.
        return Format.Name == "zip" && !Ascii.IsValid(comment) && ZipComment.Read(_volumes.First) is { } bytes && Utf8.IsValid(bytes)
            ? Encoding.UTF8.GetString(bytes) : comment;
    }

    private T ReadArchiveProperty<T>(PropId id, Func<PropVariant, T> convert) =>
        Read(p => _archive.GetArchiveProperty(id, (PropVariant*)p), convert);

    private List<ArchiveEntry> ReadEntries()
    {
        uint count;
        int hr = _archive.GetNumberOfItems(&count);
        if (hr != HResult.Ok)
        {
            throw new SevenZipException(Tr.Get("errors.engine.listFailed"), hr);
        }

        var entries = new List<ArchiveEntry>(checked((int)count));
        for (uint i = 0; i < count; i++)
        {
            entries.Add(ReadEntry(i, entries.Count > 0 ? entries[^1].Method : null));
        }

        return entries;
    }

    /// <param name="index">Number of the item.</param>
    /// <param name="knownMethod">Method of the item before, which most often is the same text.</param>
    private ArchiveEntry ReadEntry(uint index, string? knownMethod)
    {
        uint attributes = (uint)(ReadNumber(index, PropId.Attrib) ?? 0);
        uint? unixMode = (uint?)ReadNumber(index, PropId.PosixAttrib)
            ?? ((attributes & UnixExtensionFlag) != 0 ? attributes >> 16 : null);
        string? linkTarget = ReadText(index, PropId.SymLink) is { Length: > 0 } target ? target : null;
        bool isSymbolicLink = (unixMode & UnixTypeMask) == UnixTypeLink || linkTarget is not null;
        bool isLink = isSymbolicLink
            || (attributes & WindowsReparsePoint) != 0
            || !string.IsNullOrEmpty(ReadText(index, PropId.HardLink));

        // Single-file formats such as xz store no name.
        string path = ReadText(index, PropId.Path) is { Length: > 0 } stored ? stored : DefaultName();

        return new ArchiveEntry(
            (int)index,
            path,
            ReadFlag(index, PropId.IsDir),
            (long?)ReadNumber(index, PropId.Size),
            (long?)ReadNumber(index, PropId.PackSize),
            ReadTime(index, PropId.MTime),
            ReadFlag(index, PropId.Encrypted),
            (uint?)ReadNumber(index, PropId.Crc),
            ReadText(index, PropId.Method, knownMethod),
            isLink,
            (UnixFileMode?)(unixMode & 0xFFF))
        {
            Comment = ReadText(index, PropId.Comment) is { Length: > 0 } comment ? comment : null,
            IsSpecial = ReadFlag(index, PropId.IsAltStream) || ReadFlag(index, PropId.IsAnti),
            IsSymbolicLink = isSymbolicLink,
            LinkTarget = linkTarget,
        };
    }

    // These run many times for each item of an archive, so they do without delegates.
    private ulong? ReadNumber(uint index, PropId id)
    {
        PropVariant value = default;
        ReadItemProperty(index, id, &value);
        ulong? result = value.AsUInt64();
        ClearIfNeeded(&value);
        return result;
    }

    private bool ReadFlag(uint index, PropId id)
    {
        PropVariant value = default;
        ReadItemProperty(index, id, &value);
        bool result = value.AsBool() ?? false;
        ClearIfNeeded(&value);
        return result;
    }

    private DateTime? ReadTime(uint index, PropId id)
    {
        PropVariant value = default;
        ReadItemProperty(index, id, &value);
        DateTime? result = value.AsDateTimeUtc();
        ClearIfNeeded(&value);
        return result;
    }

    private string? ReadText(uint index, PropId id, string? known = null)
    {
        PropVariant value = default;
        ReadItemProperty(index, id, &value);
        try
        {
            return value.AsString(known);
        }
        finally
        {
            ClearIfNeeded(&value);
        }
    }

    private void ReadItemProperty(uint index, PropId id, PropVariant* value)
    {
        int hr = _archive.GetProperty(index, id, value);
        if (hr != HResult.Ok)
        {
            _library.Clear(value);
            throw new SevenZipException(Tr.Get("errors.engine.detailsFailed"), hr);
        }
    }

    private void ClearIfNeeded(PropVariant* value)
    {
        if (value->MayOwnMemory)
        {
            _library.Clear(value);
        }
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
            return hr == HResult.Ok ? convert(value) : throw new SevenZipException(Tr.Get("errors.engine.detailsFailed"), hr);
        }
        finally
        {
            _library.Clear(&value);
        }
    }

    /// <summary>The same archive file, opened once more without reading the list of items.</summary>
    private sealed class Copy(IInArchive archive, Volumes volumes) : IDisposable
    {
        public IInArchive Archive => archive;

        public Volumes Volumes => volumes;

        /// <summary>Returns null if the file does not open as before.</summary>
        public static Copy? TryOpen(SevenZipLibrary library, ArchiveFormat format, string path, int itemCount, CancellationToken cancellationToken)
        {
            var volumes = new Volumes(path);
            IInArchive? native = null;
            bool opened = false;
            try
            {
                native = library.CreateHandler<IInArchive>(format);
                var context = new OperationContext(library, null, cancellationToken);
                volumes.Context = context;
                ulong maxStart = MaxStartScan;
                int hr = native.Open(volumes.FirstAdapter, &maxStart, new OpenCallback(context, volumes));
                context.ThrowIfStopped();
                volumes.Context = null;
                uint count;
                opened = hr == HResult.Ok && native.GetNumberOfItems(&count) == HResult.Ok && count == itemCount;
                return opened ? new Copy(native, volumes) : null;
            }
            finally
            {
                if (!opened)
                {
                    Close(native, volumes);
                }
            }
        }

        public void Dispose() => Close(archive, volumes);

        private static void Close(IInArchive? archive, Volumes volumes)
        {
            if (archive is not null)
            {
                archive.Close();
                SevenZipLibrary.Release(archive);
            }

            volumes.Dispose();
        }
    }
}