namespace PituZip.Engine.Tests;

public sealed class FileSystemInfoExtensionsTests : ArchiveTestBase
{
    [Fact]
    public void Tells_links_from_files_and_folders()
    {
        Directory.CreateDirectory(Output);
        string file = Path.Combine(Output, "file");
        string fileLink = Path.Combine(Output, "file-link");
        string folderLink = Path.Combine(Output, "folder-link");
        string brokenLink = Path.Combine(Output, "broken-link");
        File.WriteAllText(file, "x");
        File.CreateSymbolicLink(fileLink, file);
        Directory.CreateSymbolicLink(folderLink, Output);
        Directory.CreateSymbolicLink(brokenLink, Path.Combine(Output, "none"));

        Assert.False(new FileInfo(file).IsLink);
        Assert.False(new DirectoryInfo(Output).IsLink);
        Assert.False(new FileInfo(Path.Combine(Output, "none")).IsLink);
        Assert.True(new FileInfo(fileLink).IsLink);
        Assert.True(new FileInfo(folderLink).IsLink);
        Assert.True(new DirectoryInfo(folderLink).IsLink);
        Assert.True(new DirectoryInfo(brokenLink).IsLink);
        Assert.True(SafePath.CrossesLink(Output, ["broken-link", "a"]));
        Assert.True(SafePath.CrossesLink(Output, ["folder-link"]));
        Assert.False(SafePath.CrossesLink(Output, ["none", "a"]));
    }
}