using CommunityToolkit.Mvvm.Input;

using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

// Saving what is left of a damaged archive.
public sealed partial class MainWindowViewModel
{
    // An open archive in which damaged files were found. The engine only tells about damage to the archive as a whole.
    private SevenZipArchive? _foundDamaged;

    /// <summary>True if the shown archive is known to be damaged.</summary>
    public bool IsDamaged => IsArchiveShown && _archive is { } archive && (archive.HasErrors || archive == _foundDamaged);

    // What was inside an encrypted file must not end up on the disk without a password.
    private bool CanRescue => CanWorkOnArchive && IsDamaged && !IsDecrypted && _outer.All(o => !o.Archive.IsEncrypted && SourceOf(o.Archive) is null);

    /// <summary>Writes the files of the damaged archive that are whole to a new one beside it. The damaged one stays.</summary>
    [RelayCommand(CanExecute = nameof(CanRescue))]
    private async Task RescueAsync()
    {
        SevenZipArchive archive = _archive!;
        string source = OutermostPath!;
        string name = NameOf(archive);
        if (!await AllowsMemoryAsync(archive, [.. archive.Entries], name))
        {
            return;
        }

        IOutputFormat format = RescueFormat(archive);
        string title = Tr.Get("dialogs.rescue.newName", HasOuter ? Path.GetFileNameWithoutExtension(name) : FolderNameFor(source));
        string target = Path.Combine(Path.GetDirectoryName(source)!, $"{title}.{format.Extension}");
        for (int number = 2; Path.Exists(target); number++)
        {
            target = Path.Combine(Path.GetDirectoryName(source)!, $"{title} ({number}).{format.Extension}");
        }

        PasswordFinder finder = FindPasswordFor(Path.GetFileName(archive.FilePath));
        bool needsPassword = archive is { IsEncrypted: true, Password: null };
        bool wasWrong = false;
        OperationSummary? summary = null;
        while (summary is null)
        {
            if (needsPassword)
            {
                if (await finder.NextAsync(wasWrong) is not { } password)
                {
                    archive.Password = wasWrong ? null : archive.Password;
                    ShowFolderStatus();
                    return;
                }

                archive.Password = password;
            }

            bool completed = await RunAsync(Tr.Get("status.busy.rescuing", name), (progress, token) =>
            {
                try
                {
                    summary = Rescue(archive, format, source, target, progress, token);
                }
                catch (ArchivePasswordException)
                {
                    wasWrong = needsPassword;
                }
            });
            if (!completed || _disposed)
            {
                return;
            }

            needsPassword = true;
        }

        await finder.AcceptAsync();
        string result = Tr.Get("status.done.rescued", CountItems(summary.SucceededCount), Path.GetFileName(target));
        Status = result;
        await Start.RefreshAsync();
        if (summary.Issues.Count > 0 || archive.HasErrors)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("dialogs.rescue.title"),
                $"{result}. {(archive.HasErrors ? Tr.Get("dialogs.rescue.mayMissMore") : Tr.Get("dialogs.rescue.lost"))}", [.. summary.Issues.Select(i => i.Describe())]);
        }
    }

    /// <summary>The format of the damaged archive if PituZip can write it, or else 7z, which can hold the same.</summary>
    private IOutputFormat RescueFormat(SevenZipArchive archive) =>
        Extensions.Formats.FirstOrDefault(f => !f.HoldsOneFile && f.CanOpen && f.Extension.Equals(archive.Format.Name, StringComparison.OrdinalIgnoreCase)
            && (!archive.IsEncrypted || (f.Encryptions.Count > 0 && f.CheckPassword(archive.Password ?? string.Empty) is null)))
        ?? Extensions.Formats.First(f => f.Extension == "7z");

    /// <summary>Unpacks what is whole, writes it to a hidden folder, tests it, and then moves it to its place.</summary>
    private OperationSummary Rescue(SevenZipArchive archive, IOutputFormat format, string source, string target, IProgress<OperationProgress> progress,
        CancellationToken token)
    {
        string unpacked = CreateTemporaryFolder();
        string hidden = Path.Combine(Path.GetDirectoryName(target)!, $".{Guid.NewGuid():N}.7zpart");
        try
        {
            OperationSummary read = archive.ExtractWhole(unpacked, progress, token);
            SourceScan scan = SourceScan.Run(Directory.EnumerateFileSystemEntries(unpacked).Order(StringComparer.Ordinal), cancellationToken: token);
            if (scan.Items.All(i => i.IsDirectory))
            {
                throw new SevenZipException(Tr.Get("errors.rescue.nothing"));
            }

            CreatePrivateFolder(hidden);
            string written = Path.Combine(hidden, Path.GetFileName(target));
            var settings = new CompressionSettings
            {
                Strength = Settings.Strength,
                Password = archive.IsEncrypted ? archive.Password : null,
                EncryptNames = archive.HasEncryptedNames && format.Options.HasFlag(FormatOptions.EncryptNames),
                Comment = format.Options.HasFlag(FormatOptions.Comment) ? archive.Comment : null,
            };
            OperationSummary summary = Guard(format.Name, () => format.Create(new OutputJob(_library.Value, written, scan.Items, settings, Overwrite: false, progress, token)));
            using (SevenZipArchive check = _library.Value.Open(written, settings.Password, token))
            {
                if (check.HasErrors || !check.Test(null, progress, token).IsSuccess)
                {
                    throw new SevenZipException(Tr.Get("errors.engine.checkFailed"));
                }
            }

            DownloadMark.Copy(source, written);
            File.Move(written, target);
            return new OperationSummary(summary.SucceededCount, [.. read.Issues, .. scan.Issues, .. summary.Issues]);
        }
        finally
        {
            TemporaryFolder.DeleteQuietly(unpacked);
            TemporaryFolder.DeleteQuietly(hidden);
        }
    }

    /// <summary>Remembers that the shown archive has damaged files, if these problems say so.</summary>
    private void NoteDamage(SevenZipArchive archive, IReadOnlyList<EntryIssue> issues, int succeeded)
    {
        // For 7z, damage in an encrypted file looks like a wrong password. If that password fits other files, it is damage.
        if (issues.Any(i => i.Status is EntryStatus.DataError or EntryStatus.CrcError or EntryStatus.HeadersError or EntryStatus.UnexpectedEnd
            or EntryStatus.Unavailable || (i.Status == EntryStatus.WrongPassword && succeeded > 0)))
        {
            _foundDamaged = archive;
            OnPropertyChanged(nameof(IsDamaged));
            RescueCommand.NotifyCanExecuteChanged();
        }
    }
}