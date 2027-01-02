using CommunityToolkit.Mvvm.Input;

using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

// Writing archives again: in another format, with other compression or with another password.
public sealed partial class MainWindowViewModel
{
    private bool CanConvert => (CanWorkOnArchive && Link is null) || (IsIdle && IsDiskShown && Start.HasOnlyArchivesSelected);

    /// <summary>Converts the open archive, or those selected on disk. The old ones stay, or go to the trash if the user wants that.</summary>
    [RelayCommand(CanExecute = nameof(CanConvert))]
    private async Task ConvertAsync()
    {
        string? shown = IsArchiveShown ? OutermostPath : null;
        string? password = shown is null || IsNested ? null : _archive!.Password;
        IReadOnlyList<string> archives = shown is null ? SelectedArchives() : [shown];
        if (archives.Count == 0
            || await _dialogs.AskConvertAsync(archives, Path.Combine(Path.GetDirectoryName(archives[0])!, FolderNameFor(archives[0]))) is not { } request)
        {
            return;
        }

        if (Extensions.Formats.FirstOrDefault(f => f.Id == request.Format) is not { } format)
        {
            await _dialogs.ShowMessageAsync(Tr.Get("errors.create.unknownFormat.title"), Tr.Get("errors.create.unknownFormat.message", request.Format));
            return;
        }

        IArchiveEncryption? outer = request.OuterEncryption is null ? null : Extensions.Encryptions.First(e => e.Id == request.OuterEncryption);
        var job = new Conversion(request, format, outer, archives.Count == 1);
        await RunBatchAsync(archives, password, n => Tr.Get("status.done.converted", n), n => Tr.Get("status.done.converted", n), () => ConvertOpenAsync(job));
        if (_disposed || archives.Count > 1)
        {
            return;
        }

        string status = Status;
        if (shown is null)
        {
            if (job.Result is { } created)
            {
                await Start.ShowFileAsync(created);
            }
        }
        else if ((job.Result ?? shown) is { } next && File.Exists(next))
        {
            await OpenPathAsync(next, job.Result is null ? password : request.Password, string.Empty);
        }

        Status = status;
    }

    /// <summary>
    /// Converts the archive that is open now: unpacks it to a private folder, writes the new one to a hidden folder beside its place,
    /// tests it, and only then touches anything the user can see. Problems are added to the batch.
    /// </summary>
    /// <returns>False if it was stopped.</returns>
    private async Task<bool> ConvertOpenAsync(Conversion job)
    {
        SevenZipArchive archive = _archive!;
        if (archive.HasErrors)
        {
            // The batch says so.
            return false;
        }

        string source = OutermostPath!;
        SevenZipArchive outermost = HasOuter ? _outer[0].Archive : archive;
        IReadOnlyList<string> oldFiles = SourceOf(outermost) is null ? outermost.FilePaths : [source];
        string? comment = archive.Comment;
        if (job.Request.Password is null && !job.MayLosePassword
            && _outer.Select(o => o.Archive).Append(archive).Any(a => a.IsEncrypted || SourceOf(a) is not null))
        {
            job.MayLosePassword = await _dialogs.ConfirmAsync(Tr.Get("dialogs.convert.unprotected.title"),
                Tr.Get("dialogs.convert.unprotected.message", Path.GetFileName(source)), Tr.Get("dialogs.convert.unprotected.button"));
            if (!job.MayLosePassword)
            {
                _batch!.Add(Tr.Get("errors.convert.unprotected"));
                return false;
            }
        }

        string? unpacked = null, hidden = null;
        try
        {
            unpacked = CreateTemporaryFolder();
            if (await UnpackForConversionAsync(archive, unpacked) is not { } missing)
            {
                return false;
            }

            string folder = Path.GetDirectoryName(job.IsOnly ? Path.GetFullPath(job.Request.Path) : source)!;
            string wanted = job.IsOnly ? Path.GetFileName(job.Request.Path)
                : $"{FolderNameFor(source)}.{(job.Request.SelfExtracting ? SelfExtractor.Extension : job.Format.Extension)}";
            hidden = Path.Combine(folder, $".{Guid.NewGuid():N}.7zpart");
            string whole = Path.Combine(hidden, wanted);
            CompressRequest settings = job.Request with { Comment = job.Format.Options.HasFlag(FormatOptions.Comment) && !job.Request.SelfExtracting ? comment : null };
            if (!await WriteConvertedAsync(job, settings, unpacked, hidden, whole, source, archive.Entries.Count(e => !e.IsDirectory) - missing))
            {
                return false;
            }

            // Windows does not move a file that is in use.
            CloseArchive();
            return await PutInPlaceAsync(job, hidden, folder, wanted, source, oldFiles, mayTrash: missing == 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _batch?.Add(e.Message);
            return false;
        }
        finally
        {
            foreach (string folder in new[] { unpacked, hidden }.OfType<string>())
            {
                await Task.Run(() => TemporaryFolder.DeleteQuietly(folder));
            }
        }
    }

    /// <summary>
    /// Unpacks everything. Hard links, and links that lead out of the archive, are the only thing that may be missing; they are listed as problems.
    /// </summary>
    /// <returns>The number of links that are missing, or null if the archive cannot be converted.</returns>
    private async Task<int?> UnpackForConversionAsync(SevenZipArchive archive, string folder)
    {
        var issues = new List<EntryIssue>();
        int problems = _batch!.Problems.Count;
        bool finished = await ProcessAsync(archive, [.. archive.Entries], n => Tr.Get("status.busy.converting", n), n => Tr.Get("status.done.unpacked", n),
            (entries, progress, token) =>
            {
                OperationSummary summary = archive.Extract(folder, entries, OverwriteMode.Skip, progress, token);
                issues.RemoveAll(i => i.Status == EntryStatus.WrongPassword);
                issues.AddRange(summary.Issues);
                return summary;
            });
        if (!finished || _disposed)
        {
            return null;
        }

        int missing = issues.Count(i => i.Status is EntryStatus.LinkSkipped or EntryStatus.SpecialItemSkipped);
        if (missing < issues.Count || _batch.Problems.Count - problems > missing)
        {
            _batch.Add(Tr.Get("errors.convert.incomplete"));
            return null;
        }

        return missing;
    }

    /// <summary>Writes the new archive to the hidden folder and tests it.</summary>
    private async Task<bool> WriteConvertedAsync(Conversion job, CompressRequest settings, string unpacked, string hidden, string whole, string source,
        int expected)
    {
        string name = Path.GetFileName(whole);
        string? problem = null;
        bool completed = await RunAsync(Tr.Get("status.busy.creating", name), (progress, token) =>
        {
            SourceScan scan = SourceScan.Run(Directory.EnumerateFileSystemEntries(unpacked).Order(StringComparer.Ordinal), cancellationToken: token);
            if (scan.Issues.Count > 0 || scan.Items.Count(i => !i.IsDirectory) < expected)
            {
                // Such as two names that are the same for this disk.
                problem = Tr.Get("errors.convert.incomplete");
                return;
            }

            CreatePrivateFolder(hidden);
            string first = settings.VolumeBytes is null ? whole : SplitFile.PartPath(whole, 1);
            var output = new OutputJob(_library.Value, whole, [.. WithoutSystemFiles(scan, settings)], settings, Overwrite: false, progress, token);
            string result = job.Outer is null ? first : $"{whole}.{job.Outer.Extension}";

            // An encryption around the archive reads the file back and compares it on its own.
            OperationSummary summary = job.Outer is null ? Guard(job.Format.Name, () => job.Format.Create(output))
                : CreateEncrypted(job.Format, job.Outer, output, result);
            if (!summary.IsSuccess)
            {
                problem = Tr.Get("errors.convert.incomplete");
            }
            else if (job.Outer is null && job.Format.CanOpen)
            {
                using SevenZipArchive written = _library.Value.Open(result, settings.Password, token);
                problem = !written.HasErrors && written.Test(null, progress, token).IsSuccess ? null : Tr.Get("errors.engine.checkFailed");
            }

            foreach (string file in Directory.EnumerateFiles(hidden))
            {
                DownloadMark.Copy(source, file);
            }
        });
        if (problem is not null)
        {
            _batch!.Add(problem);
        }

        return completed && problem is null && !_disposed;
    }

    /// <summary>Moves the new files out of the hidden folder, and the old ones to the trash if the user wants that.</summary>
    private async Task<bool> PutInPlaceAsync(Conversion job, string hidden, string folder, string wanted, string source, IReadOnlyList<string> oldFiles,
        bool mayTrash)
    {
        string[] files = [.. Directory.EnumerateFiles(hidden).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];
        bool trash = job.Request.DeleteOriginals && mayTrash;
        if (job.Request.DeleteOriginals && !mayTrash)
        {
            _batch!.Add(Tr.Get("errors.convert.oldStays"));
        }

        // Only if a new file needs the name does the old archive go first. It can be brought back from the trash.
        bool sameName = files.Any(f => oldFiles.Contains(Path.Combine(folder, f), StringComparer.OrdinalIgnoreCase));
        if (trash && sameName)
        {
            trash = false;
            if (await _dialogs.MoveToTrashAsync(oldFiles) is { } problem)
            {
                _batch!.Add(problem);
            }
        }

        string stem = wanted;
        string ending = job.Request.SelfExtracting ? "." + SelfExtractor.Extension : "." + job.Format.Extension;
        for (int number = 2; files.Any(f => Path.Exists(Path.Combine(folder, stem + f[wanted.Length..]))); number++)
        {
            stem = wanted.EndsWith(ending, StringComparison.OrdinalIgnoreCase) ? $"{wanted[..^ending.Length]} ({number}){ending}" : $"{wanted} ({number})";
        }

        foreach (string file in files)
        {
            File.Move(Path.Combine(hidden, file), Path.Combine(folder, stem + file[wanted.Length..]));
        }

        job.Result = Path.Combine(folder, stem + files[0][wanted.Length..]);
        if (trash && await _dialogs.MoveToTrashAsync(oldFiles) is { } failed)
        {
            _batch!.Add(failed);
        }

        return true;
    }

    /// <summary>Creates a folder that others cannot look into.</summary>
    private static void CreatePrivateFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>What to do with each archive.</summary>
    /// <param name="request">The user's choices.</param>
    /// <param name="format">The new format.</param>
    /// <param name="outer">The encryption around the new archive, or null.</param>
    /// <param name="isOnly">True for one archive, whose new name the user chose.</param>
    private sealed class Conversion(CompressRequest request, IOutputFormat format, IArchiveEncryption? outer, bool isOnly)
    {
        public CompressRequest Request => request;

        public IOutputFormat Format => format;

        public IArchiveEncryption? Outer => outer;

        public bool IsOnly => isOnly;

        /// <summary>True once the user agreed that the new archives have no password although an old one had. Asked once for all.</summary>
        public bool MayLosePassword { get; set; }

        /// <summary>The last new archive, or its first part.</summary>
        public string? Result { get; set; }
    }
}