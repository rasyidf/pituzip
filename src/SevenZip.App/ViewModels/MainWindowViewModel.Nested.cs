using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.Engine;

namespace SevenZip.App.ViewModels;

// Opening files that are inside an archive, and going into and out of archives inside archives.
public sealed partial class MainWindowViewModel
{
    // Formats that hold one file. If that is a tar archive, the user wants to see what is in it.
    private static readonly string[] SingleFileFormats = ["gzip", "bzip2", "xz", "zstd", "lzma", "Z"];

    // Opening one of these would run code from the archive.
    private static readonly HashSet<string> RunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".app", ".appimage", ".bat", ".cmd", ".com", ".command", ".cpl", ".desktop", ".exe", ".hta", ".inetloc", ".jar", ".js", ".jse",
        ".lnk", ".mpkg", ".msi", ".pif", ".pkg", ".ps1", ".py", ".reg", ".run", ".scf", ".scpt", ".scr", ".sh", ".terminal", ".tool",
        ".url", ".vbe", ".vbs", ".webloc", ".workflow", ".wsf",
    };

    // The archives around the current one, outermost first, each with the folder to go back to.
    private readonly List<(SevenZipArchive Archive, ArchiveNode Folder)> _outer = [];
    private string? _temporaryFolder;

    /// <summary>True while the shown archive comes from inside another one. It is a temporary copy, so it can only be read.</summary>
    public bool IsNested => _outer.Count > 0;

    /// <summary>The archive file on disk, also while an archive inside it is shown.</summary>
    private string? OutermostPath => _outer.Count > 0 ? _outer[0].Archive.FilePath : _archive?.FilePath;

    /// <summary>
    /// Opens an item of the list: folders and archives are shown here, other files are unpacked to a temporary
    /// folder and opened with their usual app.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenItemAsync(ArchiveNode? node)
    {
        if (node is null or { IsDirectory: true })
        {
            Navigate(node);
            return;
        }

        bool isArchive = DiskItem.HasArchiveExtension(node.Name);
        if (!isArchive && CanRun(node) && !await _dialogs.ConfirmAsync("Open a program",
            $"{node.Name} may be a program or script. Only open it if you trust where the archive came from.", "Open"))
        {
            return;
        }

        if (await UnpackToTemporaryAsync(node.Entry!) is not { } path)
        {
            return;
        }

        if (isArchive)
        {
            await OpenPathAsync(path, password: null, folder: string.Empty, nested: true);
            return;
        }

        ShowFolderStatus();
        await _dialogs.OpenFileAsync(path);
    }

    /// <summary>Goes straight to the content of files such as .tar.gz, which are one archive inside another.</summary>
    private async Task OpenOnlyTarAsync()
    {
        if (_archive is { Entries: [{ IsDirectory: false } entry] } archive
            && ((SingleFileFormats.Contains(archive.Format.Name) && entry.Path.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
                || (archive.Format.Name == "Split" && DiskItem.HasArchiveExtension(entry.Path)))
            && await UnpackToTemporaryAsync(entry) is { } path)
        {
            await OpenPathAsync(path, password: null, folder: string.Empty, nested: true);
        }
    }

    /// <summary>Unpacks one file to a new temporary folder. Returns null if that failed or was cancelled.</summary>
    private async Task<string?> UnpackToTemporaryAsync(ArchiveEntry entry)
    {
        SevenZipArchive archive = _archive!;
        string folder;
        try
        {
            _temporaryFolder ??= Directory.CreateTempSubdirectory("pituzip-").FullName;
            folder = Directory.CreateDirectory(Path.Combine(_temporaryFolder, Path.GetRandomFileName())).FullName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowMessageAsync("Something went wrong", e.Message);
            return null;
        }

        await ProcessAsync(archive, [entry], "Opening", "Opened", string.Empty,
            (batch, progress, token) => archive.Extract(folder, batch, OverwriteMode.Overwrite, progress, token));
        string? file = _disposed ? null : Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).FirstOrDefault();
        if (file is null)
        {
            DeleteQuietly(folder);
        }

        return file;
    }

    /// <summary>Closes the shown archive and goes back to the one around it.</summary>
    private void LeaveNested()
    {
        SevenZipArchive inner = _archive!;
        (_archive, ArchiveNode folder) = _outer[^1];
        _outer.RemoveAt(_outer.Count - 1);
        CloseNested(inner);
        ShowFolder(folder);
    }

    private void CloseOuter()
    {
        for (int i = _outer.Count - 1; i >= 0; i--)
        {
            if (i == 0)
            {
                _outer[i].Archive.Dispose();
            }
            else
            {
                CloseNested(_outer[i].Archive);
            }
        }

        _outer.Clear();
    }

    private static void CloseNested(SevenZipArchive archive)
    {
        archive.Dispose();
        DeleteQuietly(Path.GetDirectoryName(archive.FilePath)!);
    }

    private static bool CanRun(ArchiveNode node) => RunnableExtensions.Contains(Path.GetExtension(node.Name))
        || (node.Entry?.UnixMode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) > 0;

    /// <summary>Removes temporary files. One that another program still uses is left for the system to clean up.</summary>
    private static void DeleteQuietly(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}