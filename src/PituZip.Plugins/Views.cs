using System.Security.Cryptography;

using Avalonia.Controls;

using PituZip.Engine;

namespace PituZip.Plugins;

/// <summary>A file or folder in an open archive.</summary>
public interface IArchiveItem
{
    /// <summary>Name without the folder.</summary>
    string Name { get; }

    /// <summary>Path from the archive root, with '/' separators.</summary>
    string FullPath { get; }

    /// <summary>Path of the folder it is in; empty at the top.</summary>
    string FolderText { get; }

    /// <summary>True for folders.</summary>
    bool IsDirectory { get; }

    /// <summary>Unpacked size; for folders, the total inside.</summary>
    long? Size { get; }

    /// <summary>Last modified time in UTC, if recorded.</summary>
    DateTime? ModifiedUtc { get; }

    /// <summary>Short type label, such as "PDF file".</summary>
    string KindText { get; }

    /// <summary>What the archive records about it. Null for folders that only exist as part of a path.</summary>
    ArchiveEntry? Entry { get; }

    /// <summary>Content of a folder.</summary>
    IReadOnlyList<IArchiveItem> Items { get; }

    /// <summary>Everything below a folder, at any depth.</summary>
    IEnumerable<IArchiveItem> Descendants();
}

/// <summary>A column in the list of an open archive.</summary>
/// <param name="Id">Stable id, stored in the user's settings.</param>
/// <param name="Header">Column title.</param>
/// <param name="Text">Gives the text for an item. Called often, so keep it quick.</param>
public sealed record ListColumn(string Id, string Header, Func<IArchiveItem, string> Text)
{
    /// <summary>What to sort by, or null to sort by the text.</summary>
    public Func<IArchiveItem, IComparable?>? SortKey { get; init; }

    /// <summary>Width in pixels at first.</summary>
    public double Width { get; init; } = 100;

    /// <summary>True if the text and its title are at the right, as for sizes and other numbers.</summary>
    public bool IsNumber { get; init; }

    /// <summary>True if it is shown until the user hides it.</summary>
    public bool IsDefault { get; init; }

    /// <summary>True if it also appears by itself while the list has items from several folders.</summary>
    public bool ShowForSeveralFolders { get; init; }
}

/// <summary>A way to list the content of an archive.</summary>
/// <param name="Id">Stable id, stored in the user's settings.</param>
/// <param name="Title">Name in the View menu.</param>
/// <param name="Select">Gives the items to list for the current folder. They must come from that folder.</param>
public sealed record ItemsView(string Id, string Title, Func<IArchiveItem, IEnumerable<IArchiveItem>> Select)
{
    /// <summary>True if the items come from more than one folder.</summary>
    public bool HasSeveralFolders { get; init; } = true;
}

/// <summary>What a side panel can see of the app. Use it on the UI thread only.</summary>
public interface IPanelContext
{
    /// <summary>The folder that is shown, or null while no archive is open.</summary>
    IArchiveItem? CurrentFolder { get; }

    /// <summary>The selected items.</summary>
    IReadOnlyList<IArchiveItem> Selection { get; }

    /// <summary>Raised when the folder or the selection changes.</summary>
    event EventHandler? Changed;
}

/// <summary>A panel in the sidebar, shown below the details while an archive is open.</summary>
/// <param name="Id">Stable id.</param>
/// <param name="Title">Shown above the content.</param>
/// <param name="CreateContent">Creates the content, once.</param>
public sealed record SidePanel(string Id, string Title, Func<IPanelContext, Control> CreateContent);

/// <summary>A checksum algorithm.</summary>
/// <param name="Id">Stable id.</param>
/// <param name="Name">Name for display, such as "SHA-256".</param>
/// <param name="Create">Creates a new computation.</param>
public sealed record ChecksumAlgorithm(string Id, string Name, Func<HashAlgorithm> Create);