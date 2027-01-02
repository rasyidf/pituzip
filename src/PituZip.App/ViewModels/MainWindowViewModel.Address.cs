using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;

namespace PituZip.App.ViewModels;

// The path above the list as a text that the user can change. It goes on into archives, and into archives inside those.
public sealed partial class MainWindowViewModel
{
    private int _search;

    /// <summary>True while the path is a text box and not a row of buttons.</summary>
    [ObservableProperty]
    public partial bool IsEditingAddress { get; private set; }

    /// <summary>What the user types.</summary>
    [ObservableProperty]
    public partial string AddressText { get; set; } = string.Empty;

    /// <summary>Says that there is nothing at the path, or is empty.</summary>
    [ObservableProperty]
    public partial string AddressProblem { get; private set; } = string.Empty;

    /// <summary>Path of what is shown. For an archive from a link, it starts with the server.</summary>
    private string AddressPath => !HasArchive ? Start.CurrentPath
        : string.Join(Path.DirectorySeparatorChar, [OutermostAddress, .. Breadcrumbs.Skip(1).Select(c => c.Name)]);

    private string OutermostAddress => OutermostPath ?? $"{Link!.Address.Host}{Path.DirectorySeparatorChar}{NameOf(Outermost!)}";

    partial void OnAddressTextChanged(string value) => AddressProblem = string.Empty;

    /// <summary>Lets the user change the path as text.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void EditAddress()
    {
        if (!IsExplorer)
        {
            SwitchTo(explorer: true);
        }

        AddressText = AddressPath;
        AddressProblem = string.Empty;
        IsEditingAddress = true;
    }

    /// <summary>Goes back to the buttons and stays where it is.</summary>
    [RelayCommand]
    private void CancelAddress()
    {
        _search++;
        IsEditingAddress = false;
    }

    /// <summary>Goes to what the user typed: a folder, a file, an archive, or a folder in an archive.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task GoToAddressAsync()
    {
        int search = ++_search;
        if (ToFullPath(AddressText) is { } path)
        {
            if (FindOpenLevel(path) is var (root, inside))
            {
                if (FindInside(root, inside) is { } place)
                {
                    IsEditingAddress = false;
                    await GoInsideAsync(place.Node, place.Remainder);
                    return;
                }
            }

            // Off the UI thread, as a server on the network can take long to answer.
            else if (await Task.Run(() => FindOnDisk(path)) is var (found, isFolder, rest))
            {
                if (search == _search && IsIdle && !_disposed)
                {
                    await GoToDiskAsync(found, isFolder, rest);
                }

                return;
            }
        }

        if (search == _search)
        {
            AddressProblem = Tr.Get("pages.explorer.address.notFound");
        }
    }

    private async Task GoToDiskAsync(string path, bool isFolder, string rest)
    {
        IsEditingAddress = false;
        if (isFolder)
        {
            await GoToAsync(new AddressPart(path, true, path, null));
            return;
        }

        if (rest.Length == 0 && !DiskItem.HasArchiveExtension(path, _encryptionExtensions))
        {
            if (HasArchive)
            {
                CloseArchive();
                Status = string.Empty;
            }

            await Start.ShowFileAsync(path);
            return;
        }

        await OpenPathAsync(path);
        if (rest.Length > 0 && HasArchive && OutermostPath == path)
        {
            // For a tar.gz, the tar in it is open already.
            ArchiveNode root = CurrentFolder!.PathFromRoot()[0];
            if (FindInside(root, rest) is { } place)
            {
                await GoInsideAsync(place.Node, place.Remainder);
            }
            else
            {
                ReportMissing(rest);
            }
        }
    }

    /// <summary>Shows a folder of an open archive. A file is opened if it is an archive, and the rest of the path is looked up in it.</summary>
    private async Task GoInsideAsync(ArchiveNode node, string rest)
    {
        while (true)
        {
            Navigate(node.IsDirectory ? node : node.Parent);
            if (node.IsDirectory || !LooksLikeArchive(node))
            {
                return;
            }

            await OpenItemAsync(node);
            if (_disposed || CurrentFolder?.PathFromRoot()[0] is not { } root || root == node.PathFromRoot()[0] || rest.Length == 0)
            {
                return;
            }

            if (FindInside(root, rest) is not { } place)
            {
                ReportMissing(rest);
                return;
            }

            (node, rest) = place;
        }
    }

    private void ReportMissing(string rest) => Status = $"{rest}: {Tr.Get("pages.explorer.address.notFound")}";

    /// <summary>Finds the folder or file at a path in an archive.</summary>
    /// <returns>What is there, and the rest of the path if it goes on into an archive. Null if there is nothing.</returns>
    private (ArchiveNode Node, string Remainder)? FindInside(ArchiveNode root, string inside)
    {
        ArchiveNode node = root;
        string[] names = inside.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < names.Length; i++)
        {
            if (node.Children.FirstOrDefault(c => c.Name == names[i]) is { } child)
            {
                node = child;
            }
            else if (i == 0 && names[0] == root.Name)
            {
                // The path names the tar in a tar.gz, which opens on its own.
                continue;
            }
            else
            {
                return null;
            }

            if (!node.IsDirectory && i < names.Length - 1)
            {
                return LooksLikeArchive(node) ? (node, string.Join(Path.DirectorySeparatorChar, names[(i + 1)..])) : null;
            }
        }

        return (node, string.Empty);
    }

    /// <summary>Finds the open archive that a path is in, and the path inside it. The innermost one comes first.</summary>
    private (ArchiveNode Root, string Inside)? FindOpenLevel(string path)
    {
        if (!HasArchive)
        {
            return null;
        }

        var levels = new List<(ArchiveNode Root, string Path)>();
        string address = OutermostAddress;
        foreach (ArchiveNode folder in _outer.Select(o => o.Folder).Append(CurrentFolder!))
        {
            IReadOnlyList<ArchiveNode> nodes = folder.PathFromRoot();
            address = levels.Count == 0 ? address : Path.Combine(address, nodes[0].Name);
            levels.Add((nodes[0], address));
            address = string.Join(Path.DirectorySeparatorChar, [address, .. nodes.Skip(1).Select(n => n.Name)]);
        }

        levels.Reverse();
        foreach ((ArchiveNode root, string start) in levels)
        {
            if (path == start)
            {
                return (root, string.Empty);
            }

            if (path.StartsWith(start + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return (root, path[(start.Length + 1)..]);
            }
        }

        return null;
    }

    /// <summary>Finds the longest part of a path that exists on the disk.</summary>
    /// <returns>A folder, or a file with the rest of the path, which may go on in it. Null if there is nothing.</returns>
    private static (string Path, bool IsFolder, string Remainder)? FindOnDisk(string path)
    {
        if (Directory.Exists(path))
        {
            return (path, true, string.Empty);
        }

        for (string? part = path; part is not null && !Directory.Exists(part); part = Path.GetDirectoryName(part))
        {
            if (File.Exists(part))
            {
                return (part, false, path[part.Length..].Trim(Path.DirectorySeparatorChar));
            }
        }

        return null;
    }

    /// <summary>Makes a full path of what the user typed or pasted, or null if it cannot be one.</summary>
    private string? ToFullPath(string text)
    {
        text = text.Trim();
        if (text.Length > 1 && text[0] is '"' or '\'' && text[^1] == text[0])
        {
            text = text[1..^1];
        }

        if (text.Length == 0)
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            text = Environment.ExpandEnvironmentVariables(text).Replace('/', '\\');
        }

        if (text[0] == '~' && (text.Length == 1 || text[1] == Path.DirectorySeparatorChar))
        {
            text = Start.HomeFolder + text[1..];
        }

        try
        {
            if (HasArchive && Link is not null && !Path.IsPathRooted(text))
            {
                // This one is not on the disk, so its path starts with the server.
                string server = OutermostAddress;
                return Path.TrimEndingDirectorySeparator(text == server || text.StartsWith(server + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    ? text : Path.Combine(AddressPath, text));
            }

            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(text, AddressPath));
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}