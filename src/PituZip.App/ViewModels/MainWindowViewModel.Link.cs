using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Links;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

// Archives from links: read where they are if the server can send parts, or fetched into a temporary folder.
public sealed partial class MainWindowViewModel
{
    // Set while the user has to say if the work goes on without a connection. Written by the thread that waits.
    private volatile string? _lossReason;
    private readonly ManualResetEventSlim _tryAgain = new(initialState: false);

    // The archive that may fetch more than one would think, because the user said so.
    private SevenZipArchive? _fetchingAllowedFor;

    /// <summary>More than this is only fetched for a part of an archive after a question.</summary>
    internal long FetchLimit { get; set; } = 50L << 20;

    /// <summary>How long to wait for servers.</summary>
    internal LinkOptions LinkOptions { get; set; } = new();

    /// <summary>Where the open archive is on a server, also while an archive inside it is shown. Null for one on the disk.</summary>
    private LinkSource? Link => Outermost is { } outermost ? SourceOf(outermost)?.Link : null;

    /// <summary>True if there is a file on the disk for what is shown.</summary>
    private bool HasFile => Link is null;

    /// <summary>True if the file on the disk can be read now, such as for its checksum.</summary>
    public bool CanReadFile => IsIdle && HasFile;

    /// <summary>Explains the Rename button, or why it is off.</summary>
    public string RenameTip => IsArchiveShown && !HasFile ? NotForLinks : Tr.Get("ribbon.tips.rename");

    /// <summary>Explains the Delete button, or why it is off.</summary>
    public string DeleteTip => IsArchiveShown && !HasFile ? NotForLinks : Tr.Get("ribbon.tips.delete");

    /// <summary>Explains the Convert button, or why it is off.</summary>
    public string ConvertTip => IsArchiveShown && !HasFile ? NotForLinks : Tr.Get("ribbon.tips.convert");

    /// <summary>Explains the Rescue button, or why it is off.</summary>
    public string RescueTip => IsArchiveShown && !HasFile ? NotForLinks : Tr.Get("ribbon.tips.rescue");

    /// <summary>Explains the Checksum button, or why it is off.</summary>
    public string ChecksumTip => HasFile ? Tr.Get("ribbon.tips.checksum") : NotForLinks;

    /// <summary>Explains the button for the file manager, or why it is off.</summary>
    public string RevealTip => HasFile ? Tr.Get("ribbon.tips.showInFileManager") : NotForLinks;

    private static string NotForLinks => Tr.Get("ribbon.tips.notForLinks");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenFromLinkAsync()
    {
        if (await _dialogs.AskLinkAsync() is { } link)
        {
            await OpenLinkAsync(link);
        }
    }

    /// <summary>Opens an archive on a server. On failure the current archive stays open.</summary>
    /// <param name="link">The address.</param>
    public async Task OpenLinkAsync(string link)
    {
        if (IsBusy || _disposed || _batch is not null)
        {
            return;
        }

        string previousStatus = Status;
        LinkSource? source = null;
        HttpRangeStream? stream = null;
        IArchiveEncryption? encryption = null;
        bool isOpen = false;
        try
        {
            string host = Uri.TryCreate(link.Trim(), UriKind.Absolute, out Uri? address) ? address.Host : string.Empty;
            bool connected = await RunAsync(Tr.Get("status.busy.connecting", host), (_, token) =>
            {
                source = LinkSource.Connect(link, LinkOptions with { Lost = WaitForConnection }, token);
                if (source.HasRanges)
                {
                    stream = source.OpenStream();
                    stream.CancellationToken = token;
                    encryption = FindEncryption(e => EncryptedFile.Find(stream, [e]) is not null, token);
                }
            });
            if (!connected || _disposed)
            {
                Status = previousStatus;
                return;
            }

            if (stream is not null && encryption is null)
            {
                isOpen = await OpenArchiveAsync(source!.Name, new ArchiveSource(source.Name, null, source), password: null, string.Empty, nested: false,
                    previousStatus, stream);
            }
            else if (await MayFetchAsync(source!))
            {
                await FetchAndOpenAsync(source!, previousStatus);
            }
        }
        finally
        {
            if (!isOpen)
            {
                stream?.Dispose();
            }
        }
    }

    /// <summary>Asks before a whole file is fetched, and says how large it is.</summary>
    private Task<bool> MayFetchAsync(LinkSource source) => _dialogs.ConfirmAsync(Tr.Get("dialogs.fetch.title"), source.Size is { } size
        ? Tr.Get("dialogs.fetch.whole", source.Name, ArchiveNode.FormatSize(size)) : Tr.Get("dialogs.fetch.unknown", source.Name), Tr.Get("dialogs.fetch.button"));

    private async Task FetchAndOpenAsync(LinkSource source, string previousStatus)
    {
        string folder;
        try
        {
            folder = CreateTemporaryFolder();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await ReportAsync(Tr.Get("errors.title"), e.Message);
            return;
        }

        string file = Path.Combine(folder, source.Name);
        try
        {
            IArchiveEncryption? encryption = null;
            bool fetched = await RunAsync(Tr.Get("status.busy.fetching", source.Name), (progress, token) =>
            {
                // Dispose waits for this, so that it can delete the copy.
                lock (_copyLock)
                {
                    token.ThrowIfCancellationRequested();
                    source.Download(file, progress, token);
                    encryption = FindEncryption(e => EncryptedFile.Find(file, [e]) is not null, token);
                }
            });
            if (!fetched || _disposed)
            {
                return;
            }

            if (encryption is null)
            {
                await OpenArchiveAsync(file, new ArchiveSource(source.Name, null, source), password: null, string.Empty, nested: false, previousStatus);
            }
            else if (await DecryptToTemporaryAsync(encryption, file, password: null, previousStatus) is var (copy, decrypted))
            {
                if (!await OpenArchiveAsync(copy, decrypted with { Path = source.Name, Link = source }, password: null, string.Empty, nested: false, previousStatus))
                {
                    TemporaryFolder.DeleteQuietly(Path.GetDirectoryName(copy)!);
                }
            }
        }
        finally
        {
            if (!IsOpen(file))
            {
                TemporaryFolder.DeleteQuietly(folder);
            }
        }
    }

    /// <summary>
    /// Asks before a part of an archive needs much more data than its size says, as files that are packed together can only be
    /// read from the start. Asks once for each open archive.
    /// </summary>
    private async Task<bool> AllowsFetchingAsync(SevenZipArchive archive, ArchiveEntry[] entries, string name)
    {
        bool needsMore = archive.TarInside is not null || (archive.IsSolid && entries.Length < archive.Entries.Count);
        if (!archive.IsStream || !needsMore || archive.FileSize <= FetchLimit || _fetchingAllowedFor == archive)
        {
            return true;
        }

        if (!await _dialogs.ConfirmAsync(Tr.Get("dialogs.fetch.title"), Tr.Get("dialogs.fetch.together", name, ArchiveNode.FormatSize(archive.FileSize)),
            Tr.Get("dialogs.fetch.button")))
        {
            return false;
        }

        _fetchingAllowedFor = archive;
        return !_disposed;
    }

    /// <summary>Called by the thread that lost the connection. Waits until the user tries again, or stops the work.</summary>
    private bool WaitForConnection(string reason, CancellationToken token)
    {
        // Nobody waits for what goes on in the background.
        if (_cancellation is not { } running || running.Token != token)
        {
            return false;
        }

        _tryAgain.Reset();
        _lossReason = reason;
        _tryAgain.Wait(token);
        return true;
    }

    /// <summary>Shows if the running work waits for a connection. Returns true while it does.</summary>
    private bool ShowLoss(string status)
    {
        string? reason = _cancellation is { IsCancellationRequested: false } ? _lossReason : null;
        if (reason != Progress.LossReason)
        {
            Progress.ShowLoss(reason, Settings.ShowProgressWindow);
            Status = reason is null ? status : $"{Progress.StateText}. {reason}";
            TryAgainCommand.NotifyCanExecuteChanged();
        }

        return reason is not null;
    }

    private bool CanTryAgain => Progress.IsLost;

    /// <summary>Goes on after the connection was lost.</summary>
    [RelayCommand(CanExecute = nameof(CanTryAgain))]
    private void TryAgain()
    {
        _lossReason = null;
        ShowLoss(Progress.Heading);
        _tryAgain.Set();
    }
}