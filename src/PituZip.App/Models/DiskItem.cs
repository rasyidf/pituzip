using System.Globalization;

using PituZip.Engine;

namespace PituZip.App.Models;

/// <summary>A file or folder on disk, shown in the start page browser.</summary>
/// <param name="Path">Full path.</param>
/// <param name="IsDirectory">True for folders.</param>
/// <param name="Size">Size in bytes, or null for folders.</param>
/// <param name="ModifiedUtc">Last modified time in UTC.</param>
/// <param name="IsEncryptedArchive">True if the extension is that of an encryption the app knows.</param>
public sealed record DiskItem(string Path, bool IsDirectory, long? Size, DateTime ModifiedUtc, bool IsEncryptedArchive = false)
{
    // Only marks files in the list: any other file can still be opened, and the engine decides.
    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".7z", ".zip", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".xz", ".txz", ".zst", ".tzst", ".lzma",
        ".cab", ".iso", ".dmg", ".wim", ".arj", ".lzh", ".cpio", ".rpm", ".deb", ".z", ".001",
    };

    /// <summary>File or folder name.</summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>True if the extension is that of a common archive format or of an encryption.</summary>
    public bool IsArchive => !IsDirectory && (IsEncryptedArchive || HasArchiveExtension(Path));

    /// <summary>Kind of item, for the icon.</summary>
    public FileKind Kind => IsArchive ? FileKind.Archive : FileKinds.Of(Name, IsDirectory);

    /// <summary>True for files that do not look like archives.</summary>
    public bool IsPlainFile => !IsDirectory && !IsArchive;

    /// <summary>Size for display.</summary>
    public string SizeText => ArchiveNode.FormatSize(Size);

    /// <summary>Local modified time for display.</summary>
    public string ModifiedText => ModifiedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    /// <summary>True if a file name ends like that of a common archive format or of an encryption.</summary>
    /// <param name="name">File name or path.</param>
    /// <param name="encryptions">Extensions of the encryptions the app knows, without the dot.</param>
    public static bool HasArchiveExtension(string name, IReadOnlyList<string>? encryptions = null) =>
        ArchiveExtensions.Contains(System.IO.Path.GetExtension(name)) || HasExtension(name, encryptions);

    private static bool HasExtension(string name, IReadOnlyList<string>? extensions) =>
        extensions?.Any(e => name.EndsWith("." + e, StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>Lists a folder: folders first, then files, each by name.</summary>
    /// <param name="folder">Full path of the folder.</param>
    /// <param name="showHidden">Also list hidden items.</param>
    /// <param name="encryptions">Extensions of the encryptions the app knows, without the dot.</param>
    public static IReadOnlyList<DiskItem> List(string folder, bool showHidden = false, IReadOnlyList<string>? encryptions = null)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = showHidden ? 0 : FileAttributes.Hidden | FileAttributes.System };
        var items = new List<DiskItem>();
        foreach (FileSystemInfo info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
        {
            // Links report themselves as files, so ask what they lead to.
            bool isDirectory = info is DirectoryInfo || (info.IsLink && Directory.Exists(info.FullName));
            items.Add(new DiskItem(info.FullName, isDirectory, isDirectory ? null : ((FileInfo)info).Length, info.LastWriteTimeUtc,
                !isDirectory && HasExtension(info.Name, encryptions)));
        }

        return [.. items.OrderByDescending(i => i.IsDirectory).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}

/// <summary>A recently opened archive.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Folder">Its folder, shortened for display.</param>
public sealed record RecentArchive(string Path, string Folder)
{
    /// <summary>File name.</summary>
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>A folder shown in the sidebar or in the path above the file list.</summary>
/// <param name="Name">Name for display.</param>
/// <param name="Path">Full path.</param>
/// <param name="IsFirst">True for the first folder of a path.</param>
public sealed record FolderLink(string Name, string Path, bool IsFirst = false);