using System.Runtime.InteropServices.Marshalling;

namespace PituZip.Engine.Interop;

/// <summary>Receives items from the engine and writes them under a folder, or only tests them.</summary>
/// <param name="context">State of the running operation.</param>
/// <param name="entries">All items of the archive, by index.</param>
/// <param name="destination">Full path of the target folder, or null to test without writing.</param>
/// <param name="options">What to do with existing files.</param>
/// <param name="placement">Where the items go.</param>
/// <param name="downloadMark">Mark for everything that is written, if the archive has one.</param>
/// <param name="progress">Optional progress receiver.</param>
[GeneratedComClass]
internal sealed unsafe partial class ExtractCallback(
    OperationContext context,
    IReadOnlyList<ArchiveEntry> entries,
    string? destination,
    ExtractOptions options,
    ExtractPlacement placement,
    string? downloadMark,
    IProgress<OperationProgress>? progress) : IArchiveExtractCallback, ICryptoGetTextPassword, IDisposable
{
    private const int AskExtract = 0;
    private const int AskSkip = 2;

    private readonly List<EntryIssue> _issues = [];
    private readonly HashSet<string> _knownFolders = new(StringComparer.Ordinal);
    private int _succeeded;
    private ulong _total;
    private volatile ArchiveEntry? _current;
    private volatile OutStreamAdapter? _output;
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
        ArchiveEntry? current = _current;
        OutStreamAdapter? output = _output;
        return context.Run(() => progress?.Report(new OperationProgress(completed, Interlocked.Read(ref _total), current?.Path)
        {
            CurrentCompleted = output?.Written ?? 0,
            CurrentTotal = output is null ? 0 : (ulong)(current?.Size ?? 0),
        }));
    }

    public int GetStream(uint index, out ISequentialOutStream? outStream, int askExtractMode)
    {
        ISequentialOutStream? result = null;
        int hr = context.Run(() =>
        {
            DiscardFile();
            _output = null;
            _current = entries[(int)index];
            _isPending = askExtractMode != AskSkip;
            if (askExtractMode == AskExtract && destination is not null && Prepare(_current) is { } file)
            {
                _file = file;
                result = _output = new OutStreamAdapter(context, file.Stream);
            }
            else if (destination is null && _isPending && !_current.IsDirectory)
            {
                // The engine can test without it, but only this tells how far the item is.
                result = _output = new OutStreamAdapter(context, Stream.Null);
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

        if (placement.Place(segments, entry.IsDirectory) is not { } placed)
        {
            _isPending = false;
            return null;
        }

        segments = placed;
        int folderCount = entry.IsDirectory ? segments.Length : segments.Length - 1;
        if (SafePath.CrossesLink(destination!, segments.AsSpan(0, folderCount)))
        {
            Reject(entry, EntryStatus.UnsafePath, Tr.Get("errors.items.linkOnTheWay"));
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
        TryWrite(entry, () => file = PendingFile.Create(target, overwrite, downloadMark, _knownFolders));
        return file;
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