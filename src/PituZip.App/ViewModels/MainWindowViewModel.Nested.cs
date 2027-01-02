using System.Runtime.CompilerServices;

using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Links;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.App.ViewModels;

// Opening files that are inside an archive, going into and out of archives inside archives, and encrypted archives.
public sealed partial class MainWindowViewModel
{
    // Opening one of these would run code from the archive.
    private static readonly HashSet<string> RunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".app", ".appimage", ".bat", ".cmd", ".com", ".command", ".cpl", ".desktop", ".exe", ".hta", ".inetloc", ".jar", ".js", ".jse",
        ".lnk", ".mpkg", ".msi", ".pif", ".pkg", ".ps1", ".py", ".reg", ".run", ".scf", ".scpt", ".scr", ".sh", ".terminal", ".tool",
        ".url", ".vbe", ".vbs", ".webloc", ".workflow", ".wsf",
    };

    // The archives around the current one, outermost first, each with the folder to go back to.
    private readonly List<(SevenZipArchive Archive, ArchiveNode Folder)> _outer = [];
    private TemporaryFolder? _temporary;

    // The archives that are a decrypted copy or come from a link, with what the user opened.
    private readonly ConditionalWeakTable<SevenZipArchive, ArchiveSource> _sources = [];

    // Held while a decrypted copy is written or opened.
    private readonly Lock _copyLock = new();
    private readonly string[] _encryptionExtensions;

    /// <summary>
    /// True while the shown archive is from inside another one, decrypted or from a link, so it can only be read.
    /// </summary>
    public bool IsNested => HasOuter || IsCopyOrLink;

    private bool HasOuter => _outer.Count > 0;

    private bool IsCopyOrLink => _archive is not null && SourceOf(_archive) is not null;

    private SevenZipArchive? Outermost => HasOuter ? _outer[0].Archive : _archive;

    /// <summary>The archive file on disk, also while an archive inside it or its decrypted copy is shown. Null for one from a link.</summary>
    private string? OutermostPath => Outermost is { } outermost && Link is null ? SourceOf(outermost)?.Path ?? outermost.FilePath : null;

    /// <summary>Name of the encryption around the shown archive or one around it, or null if there is none.</summary>
    private string? EncryptionName => _outer.Select(o => o.Archive).Append(_archive!).Reverse()
        .Select(SourceOf).FirstOrDefault(s => s?.Encryption is not null)?.Encryption;

    private ArchiveSource? SourceOf(SevenZipArchive archive) => _sources.TryGetValue(archive, out ArchiveSource? source) ? source : null;

    private string NameOf(SevenZipArchive archive) => Path.GetFileName(SourceOf(archive)?.Path ?? archive.FilePath);

    private bool IsOpen(string file) => _archive?.FilePath == file || _outer.Any(o => o.Archive.FilePath == file);

    /// <summary>
    /// Opens an item of the list: folders and archives are shown in it, other files as the user chose.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenItemAsync(ArchiveNode? node)
    {
        if (node is null or { IsDirectory: true })
        {
            Navigate(node);
            return;
        }

        if (!LooksLikeArchive(node))
        {
            await (Settings.OpenFilesWith == FileAction.DefaultApp ? OpenInDefaultAppAsync(node) : PreviewAsync(node));
        }
        else if (await UnpackToTemporaryAsync(node.Entry!) is { } path)
        {
            await OpenNestedAsync(path);
        }
    }

    private bool LooksLikeArchive(ArchiveNode node) => !node.IsDirectory && DiskItem.HasArchiveExtension(node.Name, _encryptionExtensions);

    private Task OpenInDefaultAppAsync(ArchiveNode node) => OpenInAppAsync(node, _dialogs.OpenFileAsync);

    /// <summary>Unpacks a file to a temporary folder and opens it with an app. Asks first if it may be a program.</summary>
    /// <param name="node">The file.</param>
    /// <param name="open">Opens the unpacked file.</param>
    private async Task OpenInAppAsync(ArchiveNode node, Func<string, Task> open)
    {
        bool isProgram = CanRun(node);
        if (isProgram && !await _dialogs.ConfirmAsync(Tr.Get("dialogs.openProgram.title"),
            Tr.Get("dialogs.openProgram.message", node.Name), Tr.Get("common.actions.open")))
        {
            return;
        }

        // A program often needs the files around it.
        if (await UnpackToTemporaryAsync(node.Entry!, withOthers: isProgram) is { } path)
        {
            ShowFolderStatus();
            await open(path);
        }
    }

    /// <summary>Goes straight to the content of files such as .tar.gz, which are one archive inside another.</summary>
    private async Task OpenOnlyTarAsync()
    {
        if (_archive is { Entries: [{ IsDirectory: false } entry] } archive
            && (archive.TarInside is not null
                || (archive.Format.Name == "Split" && DiskItem.HasArchiveExtension(entry.Path, _encryptionExtensions)))
            && await UnpackToTemporaryAsync(entry) is { } path)
        {
            await OpenNestedAsync(path);
        }
    }

    /// <summary>Opens an unpacked archive inside the shown one, and removes the file if it is not kept open.</summary>
    private async Task OpenNestedAsync(string path)
    {
        try
        {
            await OpenPathAsync(path, password: null, folder: string.Empty, nested: true);
        }
        finally
        {
            if (!IsOpen(path))
            {
                TemporaryFolder.DeleteQuietly(Path.GetDirectoryName(path)!);
            }
        }
    }

    /// <summary>Unpacks a file to a new temporary folder. Returns null if that failed or was cancelled.</summary>
    /// <param name="entry">The file.</param>
    /// <param name="withOthers">Also unpack everything else in the archive.</param>
    private async Task<string?> UnpackToTemporaryAsync(ArchiveEntry entry, bool withOthers = false)
    {
        SevenZipArchive archive = _archive!;

        // A link needs the file that it leads to.
        withOthers |= entry.IsLink;
        string folder;
        try
        {
            folder = CreateTemporaryFolder();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await ReportAsync(Tr.Get("errors.title"), e.Message);
            return null;
        }

        bool finished = await ProcessAsync(archive, withOthers ? [.. archive.Entries] : [entry], n => Tr.Get("status.busy.opening", n), n => Tr.Get("status.done.opened", n),
            (batch, progress, token) => archive.Extract(folder, batch, OverwriteMode.Overwrite, progress, token));
        string? file = !finished || _disposed ? null
            : withOthers ? Path.GetFullPath(entry.Path, folder)
            : Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).FirstOrDefault();

        // An item with an unsafe path is not unpacked, and that path may lead to a file elsewhere.
        if (!File.Exists(file) || !file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            TemporaryFolder.DeleteQuietly(folder);
            return null;
        }

        return file;
    }

    /// <summary>Creates an empty folder that only this user can read, removed when the app closes at the latest.</summary>
    private string CreateTemporaryFolder() => (_temporary ??= new TemporaryFolder()).CreateSubfolder();

    /// <summary>Finds the encryption around a file. One that fails on it counts as not recognising it.</summary>
    private IArchiveEncryption? FindEncryption(Func<IArchiveEncryption, bool> isUsed, CancellationToken token)
    {
        foreach (IArchiveEncryption encryption in Extensions.Encryptions)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (isUsed(encryption))
                {
                    return encryption;
                }
            }
            catch (Exception)
            {
                // Code of a plugin can fail in any way. If the file cannot be read, opening it reports that.
            }
        }

        token.ThrowIfCancellationRequested();
        return null;
    }

    /// <summary>
    /// Decrypts a file to a new temporary folder, asking for the password until it is right. Returns null if that failed
    /// or was cancelled, and leaves nothing behind then.
    /// </summary>
    private async Task<(string Copy, ArchiveSource Source)?> DecryptToTemporaryAsync(IArchiveEncryption encryption, string path,
        string? password, string previousStatus)
    {
        string name = Path.GetFileName(path);
        string folder;
        try
        {
            folder = CreateTemporaryFolder();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await ReportAsync(Tr.Get("errors.title"), e.Message);
            return null;
        }

        var source = new ArchiveSource(path, TryRead(() => encryption.Name) ?? Tr.Get("passwords.stores.unknown"));
        string target = Path.Combine(folder, DecryptedName(name, TryRead(() => encryption.Extension)));
        bool decrypted = false;
        try
        {
            bool wasWrong = false;
            PasswordFinder finder = FindPasswordFor(name);
            while (!_disposed)
            {
                if ((password ??= await finder.NextAsync(wasWrong)) is not { } key || _disposed)
                {
                    break;
                }

                bool wrong = false;
                bool completed = await RunAsync(Tr.Get("status.busy.opening", name), (progress, token) =>
                {
                    // Dispose waits for this, so that it can delete the copy.
                    lock (_copyLock)
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            Guard(source.Encryption!, () =>
                            {
                                EncryptedFile.Decrypt(encryption, path, target, key, progress, token);
                                return true;
                            });
                        }
                        catch (ArchivePasswordException)
                        {
                            wrong = true;
                        }
                        catch (Exception) when (token.IsCancellationRequested)
                        {
                            throw new OperationCanceledException(token);
                        }

                        // A plugin may have read everything before the user cancelled.
                        if (token.IsCancellationRequested)
                        {
                            File.Delete(target);
                            token.ThrowIfCancellationRequested();
                        }
                    }
                });
                if (!completed || _disposed)
                {
                    break;
                }

                if (!wrong)
                {
                    decrypted = true;
                    await finder.AcceptAsync();
                    return (target, source);
                }

                password = null;
                wasWrong = true;
            }

            Status = previousStatus;
            return null;
        }
        finally
        {
            if (!decrypted)
            {
                TemporaryFolder.DeleteQuietly(folder);
            }
        }
    }

    /// <summary>The name of an encrypted file without the extension of the encryption, if it has that.</summary>
    private static string DecryptedName(string name, string? extension)
    {
        if (string.IsNullOrEmpty(extension) || !name.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        // A name of only dots would mean a folder.
        string stripped = name[..^(extension.Length + 1)];
        return stripped.Trim('.').Length == 0 ? name : stripped;
    }

    /// <summary>Reads a text from code that may come from a plugin, or returns null if that fails.</summary>
    private static string? TryRead(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Closes the shown archive and goes back to the one around it.</summary>
    private void LeaveNested()
    {
        SevenZipArchive inner = _archive!;
        (_archive, ArchiveNode folder) = _outer[^1];
        _outer.RemoveAt(_outer.Count - 1);
        StopInspecting();
        CloseTemporary(inner);
        ShowFolder(folder);
        _ = InspectProgramAsync(_archive);
    }

    private void CloseOuter()
    {
        for (int i = _outer.Count - 1; i >= 0; i--)
        {
            if (i == 0 && SourceOf(_outer[i].Archive) is null)
            {
                _outer[i].Archive.Dispose();
            }
            else
            {
                CloseTemporary(_outer[i].Archive);
            }
        }

        _outer.Clear();
    }

    /// <summary>Closes an archive that is a temporary copy, and deletes the copy. One that is read from a server has none.</summary>
    private static void CloseTemporary(SevenZipArchive archive)
    {
        archive.Dispose();
        if (archive.IsStream)
        {
            return;
        }

        TemporaryFolder.DeleteQuietly(Path.GetDirectoryName(archive.FilePath)!);
    }

    // The name of a link does not say what is behind it.
    private static bool CanRun(ArchiveNode node) => node.Entry is { IsLink: true } || RunnableExtensions.Contains(Path.GetExtension(node.Name))
        || (node.Entry?.UnixMode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) > 0;

    /// <summary>What the user opened, if that is not the file that is read.</summary>
    /// <param name="Path">The encrypted file, or the name of a file on a server.</param>
    /// <param name="Encryption">Name of the encryption around it, or null for none.</param>
    /// <param name="Link">Where it is on a server, or null for a file on the disk.</param>
    private sealed record ArchiveSource(string Path, string? Encryption, LinkSource? Link = null);
}