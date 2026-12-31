using System.Globalization;

using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Models;

/// <summary>A file or folder in the browsable tree of an archive.</summary>
public sealed class ArchiveNode : IArchiveItem
{
    // Only created for folders with content. Most nodes are files, and an archive can have very many.
    private List<ArchiveNode>? _children;
    private Dictionary<string, ArchiveNode>? _folders;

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
    public IReadOnlyList<ArchiveNode> Children => (IReadOnlyList<ArchiveNode>?)_children ?? [];

    /// <inheritdoc />
    IReadOnlyList<IArchiveItem> IArchiveItem.Items => Children;

    /// <inheritdoc />
    IEnumerable<IArchiveItem> IArchiveItem.Descendants() => SelfAndDescendants().Skip(1);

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

    /// <summary>Kind of item, for the icon.</summary>
    public FileKind Kind => FileKinds.Of(Name, IsDirectory);

    /// <summary>Short type label for display.</summary>
    public string KindText => IsDirectory
        ? Tr.Get("common.kinds.folder")
        : Entry is { IsLink: true } ? Tr.Get("common.kinds.link") : Path.GetExtension(Name) is { Length: > 1 } extension
            ? Tr.Get("common.kinds.typedFile", extension[1..].ToUpperInvariant())
            : Tr.Get("common.kinds.file");

    /// <summary>Builds the tree for an archive and returns its root.</summary>
    public static ArchiveNode Build(string archiveName, IEnumerable<ArchiveEntry> entries)
    {
        var root = new ArchiveNode(archiveName, null, isDirectory: true);
        ReadOnlySpan<char> separators = OperatingSystem.IsWindows() ? ['/', '\\'] : ['/'];
        foreach (ArchiveEntry entry in entries)
        {
            ArchiveNode folder = root;
            ReadOnlySpan<char> path = entry.Path;
            ReadOnlySpan<char> last = [];
            foreach (Range range in path.SplitAny(separators))
            {
                ReadOnlySpan<char> segment = path[range];
                if (segment is "" or ".")
                {
                    continue;
                }

                // Only now is it clear that the one before was a folder.
                if (!last.IsEmpty)
                {
                    folder = folder.GetOrAddFolder(last);
                }

                last = segment;
            }

            if (last.IsEmpty)
            {
                continue;
            }

            if (entry.IsDirectory)
            {
                folder.GetOrAddFolder(last).Entry = entry;
            }
            else
            {
                string name = last.Length == path.Length ? entry.Path : last.ToString();
                (folder._children ??= []).Add(new ArchiveNode(name, folder, isDirectory: false) { Entry = entry, Size = entry.Size, FileCount = 1 });
                for (ArchiveNode? ancestor = folder; ancestor is not null; ancestor = ancestor.Parent)
                {
                    ancestor.FileCount++;
                    ancestor.Size = (ancestor.Size ?? 0) + (entry.Size ?? 0);
                }
            }
        }

        foreach (ArchiveNode node in root.SelfAndDescendants())
        {
            node._children?.Sort(Compare);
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
            if (node._folders?.GetValueOrDefault(name) is not { } next)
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
    public static string FormatSize(long? bytes) => FileSize.Format(bytes);

    /// <summary>This node and everything below it.</summary>
    public IEnumerable<ArchiveNode> SelfAndDescendants()
    {
        // Uses a stack, since an untrusted archive can nest folders deeply enough to overflow recursion.
        var pending = new Stack<ArchiveNode>([this]);
        while (pending.TryPop(out ArchiveNode? node))
        {
            yield return node;
            if (node._children is null)
            {
                continue;
            }

            foreach (ArchiveNode child in node._children)
            {
                pending.Push(child);
            }
        }
    }

    private ArchiveNode GetOrAddFolder(ReadOnlySpan<char> name)
    {
        _folders ??= new Dictionary<string, ArchiveNode>(StringComparer.Ordinal);
        if (!_folders.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out ArchiveNode? folder))
        {
            folder = new ArchiveNode(name.ToString(), this, isDirectory: true);
            _folders.Add(folder.Name, folder);
            (_children ??= []).Add(folder);
        }

        return folder;
    }

    /// <summary>Order of a list: folders first, then by name.</summary>
    internal static int Compare(ArchiveNode a, ArchiveNode b) => a.IsDirectory != b.IsDirectory
        ? (a.IsDirectory ? -1 : 1)
        : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
}