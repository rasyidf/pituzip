namespace SevenZip.App.Models;

/// <summary>A folder in the path above the list of an archive.</summary>
/// <param name="Node">The folder, or the root of an archive.</param>
/// <param name="IsFirst">True for the first folder of the path.</param>
public sealed record Crumb(ArchiveNode Node, bool IsFirst)
{
    /// <summary>Name for display.</summary>
    public string Name => Node.Name;
}