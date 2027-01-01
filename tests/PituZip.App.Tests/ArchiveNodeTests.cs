using System.Globalization;

using PituZip.App.Models;
using PituZip.Engine;

namespace PituZip.App.Tests;

public sealed class ArchiveNodeTests
{
    private static ArchiveEntry Entry(int index, string path, long? size = null, bool folder = false) =>
        new(index, path, folder, size, null, null, false, null, null, false, null);

    [Fact]
    public void Builds_folders_that_exist_only_in_paths()
    {
        ArchiveNode root = ArchiveNode.Build("a.zip",
            [Entry(0, "z.txt", 5), Entry(1, "b/deep/x.txt", 10), Entry(2, "b", folder: true), Entry(3, "b/a.txt", 1)]);

        Assert.Equal(["b", "z.txt"], root.Children.Select(c => c.Name));
        ArchiveNode folder = root.Children[0];
        Assert.Equal(2, folder.Entry!.Index);
        Assert.Equal(["deep", "a.txt"], folder.Children.Select(c => c.Name));
        Assert.Null(folder.Children[0].Entry);
        Assert.Equal(11, folder.Size);
        Assert.Equal(16, root.Size);
        Assert.Equal(3, root.FileCount);
        Assert.Equal([1, 2, 3], folder.CollectEntries().Select(e => e.Index).Order());
    }

    [Fact]
    public void Keeps_files_with_the_same_name_and_survives_odd_paths()
    {
        ArchiveNode root = ArchiveNode.Build("a.zip", [Entry(0, "a"), Entry(1, "a"), Entry(2, "/"), Entry(3, "./b"), Entry(4, "a/c")]);
        Assert.Equal(["a", "a", "a", "b"], root.Children.Select(c => c.Name));
        Assert.True(root.Children[0].IsDirectory);
    }

    [Fact]
    public void Handles_very_deep_folders()
    {
        ArchiveNode root = ArchiveNode.Build("a.zip", [Entry(0, string.Concat(Enumerable.Repeat("d/", 30_000)) + "f", 1)]);
        Assert.Single(root.CollectEntries());
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1023 B")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(long.MaxValue, "8 EB")]
    public void Formats_sizes(long? size, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Assert.Equal(expected, ArchiveNode.FormatSize(size));
    }

    [Fact]
    public void Build_handles_odd_paths_and_items_without_content()
    {
        ArchiveNode root = ArchiveNode.Build("a.zip", [Entry(0, "./a//b/./c.txt", 1), Entry(1, "."), Entry(2, "a/d/", folder: true)]);
        Assert.Equal(["a", "a/d", "a/b", "a/b/c.txt"], root.SelfAndDescendants().Skip(1).Select(n => n.FullPath));
        Assert.Empty(root.FindFolder("a/d").Children);
        Assert.Same(root.Children[0], root.FindFolder("a/none"));
        Assert.Empty(ArchiveNode.Build("empty.zip", []).Children);
    }
}