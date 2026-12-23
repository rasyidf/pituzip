using System.Globalization;

using SevenZip.Engine;

namespace SevenZip.App.Models;

/// <summary>A file or folder in the browsable tree of an archive.</summary>
public sealed class ArchiveNode
{
    private readonly List<ArchiveNode> _children = [];
    private readonly Dictionary<string, ArchiveNode> _folders = new(StringComparer.Ordinal);

    private ArchiveNode(string name, ArchiveNode? parent, bool isDirectory)
    {
        Name = name;
        Parent = parent;
        IsDirectory = isDirectory;
    }

    /// <summary>Name shown in the list. For the root it is the archive's file name.</summary>
    public string Name { get; }

    /// <summary>The containing folder, or null for the root.</summary>
    public ArchiveNode? Parent { get; }

    /// <summary>True for folders and the root.</summary>
    public bool IsDirectory { get; }

    /// <summary>The archive item. Null for the root and for folders the archive only implies through file paths.</summary>
    public ArchiveEntry? Entry { get; private set; }

    /// <summary>Folders first, then files, each by name.</summary>
    public IReadOnlyList<ArchiveNode> Children => _children;

    /// <summary>Unpacked size; for folders, the total of the known sizes inside.</summary>
    public long? Size { get; private set; }

    /// <summary>Number of files here or below.</summary>
    public int FileCount { get; private set; }

    /// <summary>Last modified time in UTC, if recorded.</summary>
    public DateTime? ModifiedUtc => Entry?.ModifiedUtc;

    /// <summary>True if a password is needed to extract this file.</summary>
    public bool IsEncrypted => Entry?.IsEncrypted ?? false;

    /// <summary>Size for display.</summary>
    public string SizeText => FormatSize(Size);

    /// <summary>Local modified time for display.</summary>
    public string ModifiedText => ModifiedUtc?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;

    /// <summary>Short type label for display.</summary>
    public string KindText => IsDirectory
        ? "Folder"
        : Entry is { IsLink: true } ? "Link" : Path.GetExtension(Name) is { Length: > 1 } extension
            ? extension[1..].ToUpperInvariant() + " file"
            : "File";

    /// <summary>Builds the tree for an archive and returns its root.</summary>
    public static ArchiveNode Build(string archiveName, IEnumerable<ArchiveEntry> entries)
    {
        var root = new ArchiveNode(archiveName, null, isDirectory: true);
        char[] separators = OperatingSystem.IsWindows() ? ['/', '\\'] : ['/'];
        foreach (ArchiveEntry entry in entries)
        {
            string[] segments = [.. entry.Path.Split(separators, StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".")];
            if (segments.Length == 0)
            {
                continue;
            }

            ArchiveNode folder = root;
            foreach (string segment in segments.AsSpan(0, segments.Length - 1))
            {
                folder = folder.GetOrAddFolder(segment);
            }

            if (entry.IsDirectory)
            {
                folder.GetOrAddFolder(segments[^1]).Entry = entry;
            }
            else
            {
                folder._children.Add(new ArchiveNode(segments[^1], folder, isDirectory: false) { Entry = entry, Size = entry.Size, FileCount = 1 });
                for (ArchiveNode? ancestor = folder; ancestor is not null; ancestor = ancestor.Parent)
                {
                    ancestor.FileCount++;
                    ancestor.Size = (ancestor.Size ?? 0) + (entry.Size ?? 0);
                }
            }
        }

        foreach (ArchiveNode node in root.SelfAndDescendants())
        {
            node._children.Sort(Compare);
        }

        return root;
    }

    /// <summary>The folder this item is in, as a path from the archive root.</summary>
    public string FolderText => Parent?.FullPath ?? string.Empty;

    /// <summary>The nodes from the archive root down to this one.</summary>
    public IReadOnlyList<ArchiveNode> PathFromRoot()
    {
        var path = new List<ArchiveNode>();
        for (ArchiveNode? node = this; node is not null; node = node.Parent)
        {
            path.Add(node);
        }

        path.Reverse();
        return path;
    }

    /// <summary>Path from the archive root, with '/' separators. Empty for the root.</summary>
    public string FullPath
    {
        get
        {
            var names = new Stack<string>();
            for (ArchiveNode node = this; node.Parent is not null; node = node.Parent)
            {
                names.Push(node.Name);
            }

            return string.Join('/', names);
        }
    }

    /// <summary>Finds a folder below this one, or the closest parent of it that still exists.</summary>
    public ArchiveNode FindFolder(string path)
    {
        ArchiveNode node = this;
        foreach (string name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!node._folders.TryGetValue(name, out ArchiveNode? next))
            {
                break;
            }

            node = next;
        }

        return node;
    }

    /// <summary>All archive items in this node, including the folder's own item.</summary>
    public IEnumerable<ArchiveEntry> CollectEntries() => SelfAndDescendants().Select(n => n.Entry).OfType<ArchiveEntry>();

    /// <summary>Formats a byte count, such as "1.5 MB". Returns an empty string for null.</summary>
    public static string FormatSize(long? bytes)
    {
        if (bytes is not { } value)
        {
            return string.Empty;
        }

        string[] units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];
        double scaled = value;
        int unit = 0;
        while (scaled >= 1024 && unit < units.Length - 1)
        {
            scaled /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.CurrentCulture, $"{scaled.ToString(unit == 0 ? "0" : "0.#", CultureInfo.CurrentCulture)} {units[unit]}");
    }

    /// <summary>This node and everything below it.</summary>
    public IEnumerable<ArchiveNode> SelfAndDescendants()
    {
        // Uses a stack, since an untrusted archive can nest folders deeply enough to overflow recursion.
        var pending = new Stack<ArchiveNode>([this]);
        while (pending.TryPop(out ArchiveNode? node))
        {
            yield return node;
            foreach (ArchiveNode child in node._children)
            {
                pending.Push(child);
            }
        }
    }

    private ArchiveNode GetOrAddFolder(string name)
    {
        if (!_folders.TryGetValue(name, out ArchiveNode? folder))
        {
            folder = new ArchiveNode(name, this, isDirectory: true);
            _folders.Add(name, folder);
            _children.Add(folder);
        }

        return folder;
    }

    /// <summary>Order of a list: folders first, then by name.</summary>
    internal static int Compare(ArchiveNode a, ArchiveNode b) => a.IsDirectory != b.IsDirectory
        ? (a.IsDirectory ? -1 : 1)
        : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
}