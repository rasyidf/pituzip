namespace SevenZip.App.Models;

/// <summary>A part of the path above the list: a folder on disk, an archive, or a folder in one.</summary>
/// <param name="Name">Name for display.</param>
/// <param name="IsFirst">True for the first part.</param>
/// <param name="Folder">Full path of a folder on disk, or null.</param>
/// <param name="Node">A folder in an archive or the root of one, or null.</param>
public sealed record AddressPart(string Name, bool IsFirst, string? Folder, ArchiveNode? Node);