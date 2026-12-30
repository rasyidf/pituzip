using System.Runtime.InteropServices.Marshalling;

namespace SevenZip.Engine.Interop;

/// <summary>Receives items from the engine and writes them under a folder, or only tests them.</summary>
/// <param name="context">State of the running operation.</param>
/// <param name="entries">All items of the archive, by index.</param>
/// <param name="destination">Full path of the target folder, or null to test without writing.</param>
/// <param name="options">Folders to create, and what to do with existing files.</param>
/// <param name="downloadMark">Mark for everything that is written, if the archive has one.</param>
/// <param name="progress">Optional progress receiver.</param>
[GeneratedComClass]
internal sealed unsafe partial class ExtractCallback(
    OperationContext context,
    IReadOnlyList<ArchiveEntry> entries,
    string? destination,
    ExtractOptions options,
    string? downloadMark,
    IProgress<OperationProgress>? progress) : IArchiveExtractCallback, ICryptoGetTextPassword, IDisposable
{
    private const int AskExtract = 0;
    private const int AskSkip = 2;

    private readonly List<EntryIssue> _issues = [];
    private readonly string[] _base = FindBase(entries, destination, options);
    private int _succeeded;
    private ulong _total;
    private volatile ArchiveEntry? _current;
    private bool _isPending;
    private PendingFile? _file;

    public OperationSummary Summary => new(_succeeded, _issues);

    // SetTotal and SetCompleted can be called from other threads while an item is being written.
    public int SetTotal(ulong total)
    {
        Interlocked.Exchange(ref _total, total);
        return context.IsCancelled ? HResult.Abort : HResult.Ok;
    }

    public int SetCompleted(ulong* completeValue)
    {
        ulong completed = completeValue == null ? 0 : *completeValue;
        return context.Run(() =>
            progress?.Report(new OperationProgress(completed, Interlocked.Read(ref _total), _current?.Path)));
    }

    public int GetStream(uint index, out ISequentialOutStream? outStream, int askExtractMode)
    {
        ISequentialOutStream? result = null;
        int hr = context.Run(() =>
        {
            DiscardFile();
            _current = entries[(int)index];
            _isPending = askExtractMode != AskSkip;
            if (askExtractMode == AskExtract && destination is not null && Prepare(_current) is { } file)
            {
                _file = file;
                result = new OutStreamAdapter(context, file.Stream);
            }
        });
        outStream = result;
        return hr;
    }

    public int PrepareOperation(int askExtractMode) => context.IsCancelled ? HResult.Abort : HResult.Ok;

    public int SetOperationResult(int operationResult) => context.Run(() =>
    {
        if (_isPending && _current is { } entry)
        {
            _isPending = false;
            if (operationResult != 0)
            {
                Report(entry, ToStatus(operationResult, entry.IsEncrypted));
            }
            else if (_file is null || TryWrite(entry, () => _file.Commit(entry)))
            {
                _succeeded++;
            }
        }

        DiscardFile();
    });

    public int CryptoGetTextPassword(nint* password) => context.GetPassword(password);

    /// <summary>Removes a partly written file, if the operation stopped in the middle of one.</summary>
    public void Dispose() => DiscardFile();

    /// <summary>Opens the target file, or handles the item fully (folders, skipped items) and returns null.</summary>
    private PendingFile? Prepare(ArchiveEntry entry)
    {
        if (entry.IsLink || entry.IsSpecial)
        {
            Reject(entry, entry.IsLink ? EntryStatus.LinkSkipped : EntryStatus.SpecialItemSkipped);
            return null;
        }

        string[]? segments = SafePath.Split(entry.Path, OperatingSystem.IsWindows());
        if (segments is null || (segments.Length == 0 && !entry.IsDirectory))
        {
            Reject(entry, EntryStatus.UnsafePath);
            return null;
        }

        if (Place(segments, entry.IsDirectory) is not { } placed)
        {
            _isPending = false;
            return null;
        }

        segments = placed;
        int folderCount = entry.IsDirectory ? segments.Length : segments.Length - 1;
        if (SafePath.CrossesLink(destination!, segments.AsSpan(0, folderCount)))
        {
            Reject(entry, EntryStatus.UnsafePath, "A folder on the way is a link.");
            return null;
        }

        string target = Path.Combine([destination!, .. segments]);
        if (entry.IsDirectory)
        {
            TryWrite(entry, () => DownloadMark.CreateDirectory(target, downloadMark));
            return null;
        }

        OverwriteMode overwrite = options.Overwrite;
        if (overwrite == OverwriteMode.Ask)
        {
            overwrite = options.Ask is null || !Path.Exists(target)
                ? OverwriteMode.Skip
                : options.Ask(new OverwriteQuestion(target, entry)) ?? throw new OperationCanceledException();
        }

        if (overwrite is OverwriteMode.Skip or OverwriteMode.Ask && Path.Exists(target))
        {
            Reject(entry, EntryStatus.AlreadyExists);
            return null;
        }

        PendingFile? file = null;
        TryWrite(entry, () => file = PendingFile.Create(target, overwrite, downloadMark));
        return file;
    }

    /// <summary>Works out the path below the destination. Returns null for folders that are not wanted.</summary>
    private string[]? Place(string[] segments, bool isDirectory)
    {
        if (options.Paths == PathMode.None)
        {
            return isDirectory ? null : [segments[^1]];
        }

        // Every item has the base above it, except the base itself, its parents, and items from elsewhere in the archive.
        int shared = segments.Zip(_base).TakeWhile(p => p.First == p.Second).Count();
        return shared == _base.Length && segments.Length > shared ? segments[shared..]
            : shared == segments.Length && isDirectory && _base.Length > 0 ? null
            : segments;
    }

    /// <summary>Finds the folder of the archive that becomes the destination.</summary>
    private static string[] FindBase(IReadOnlyList<ArchiveEntry> entries, string? destination, ExtractOptions options)
    {
        bool windows = OperatingSystem.IsWindows();
        if (options.Paths == PathMode.Relative)
        {
            return SafePath.Split(options.BaseFolder, windows) ?? [];
        }

        if (options.Paths != PathMode.Full || !options.AvoidDuplicateRoot || destination is null)
        {
            return [];
        }

        // Looks at the whole archive, so that a second run for items with another password uses the same place.
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(destination));
        return entries.Count > 0 && entries.All(e => SafePath.Split(e.Path, windows) is { Length: > 0 } s
            && s[0] == name && (s.Length > 1 || e.IsDirectory)) ? [name] : [];
    }

    /// <summary>Runs a disk operation; a failure is reported for this item and the run continues.</summary>
    private bool TryWrite(ArchiveEntry entry, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Reject(entry, EntryStatus.WriteError, e.Message);
            return false;
        }
    }

    private void Reject(ArchiveEntry entry, EntryStatus status, string? message = null)
    {
        _isPending = false;
        Report(entry, status, message);
    }

    private void Report(ArchiveEntry entry, EntryStatus status, string? message = null) =>
        _issues.Add(new EntryIssue(entry.Path, status, message, entry));

    private void DiscardFile()
    {
        _file?.Dispose();
        _file = null;
    }

    // 7z stores no password check, so a wrong password only shows up as damaged data.
    private static EntryStatus ToStatus(int result, bool encrypted) => (EntryStatus)result switch
    {
        EntryStatus.DataError or EntryStatus.CrcError when encrypted => EntryStatus.WrongPassword,
        >= EntryStatus.UnsupportedMethod and <= EntryStatus.WrongPassword => (EntryStatus)result,
        _ => EntryStatus.UnknownError,
    };
}