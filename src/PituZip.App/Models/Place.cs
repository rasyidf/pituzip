namespace PituZip.App.Models;

/// <summary>What a place is, for its picture.</summary>
public enum PlaceKind
{
    /// <summary>The user's home folder.</summary>
    Home,

    /// <summary>What lies on the desktop.</summary>
    Desktop,

    /// <summary>The folder for documents.</summary>
    Documents,

    /// <summary>The folder for downloads.</summary>
    Downloads,

    /// <summary>A folder that the system keeps in step with a server.</summary>
    Cloud,

    /// <summary>A disk, or a part of one.</summary>
    Disk,

    /// <summary>A folder that the user added.</summary>
    Added,
}

/// <summary>A folder in the sidebar.</summary>
/// <param name="Id">Names it in the settings. It stays the same in every language.</param>
/// <param name="Name">Name for display.</param>
/// <param name="Path">Full path.</param>
/// <param name="Kind">What it is.</param>
public sealed record Place(string Id, string Name, string Path, PlaceKind Kind)
{
    /// <summary>True if the user added it, so that it can be removed. The others can only be hidden.</summary>
    public bool IsAdded => Kind == PlaceKind.Added;
}