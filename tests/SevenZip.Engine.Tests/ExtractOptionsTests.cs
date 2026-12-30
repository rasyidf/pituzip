namespace SevenZip.Engine.Tests;

/// <summary>Folders created when extracting, and the choices for files that already exist.</summary>
public sealed class ExtractOptionsTests : ArchiveTestBase
{
    private OperationSummary Extract(string zip, ExtractOptions options, string? destination = null)
    {
        using SevenZipArchive archive = Library.Open(zip);
        return archive.Extract(destination ?? Output, options);
    }

    [Fact]
    public void Paths_can_be_left_out()
    {
        string zip = CreateZip("a.zip", ("x/", []), ("x/one.txt", Text("1")), ("x/y/two.txt", Text("2")));
        Assert.True(Extract(zip, new ExtractOptions { Paths = PathMode.None }).IsSuccess);
        Assert.Equal(["one.txt", "two.txt"], OutputFiles());
        Assert.Empty(Directory.EnumerateDirectories(Output));
    }

    [Fact]
    public void Paths_can_start_at_a_folder()
    {
        string zip = CreateZip("a.zip", ("x/", []), ("x/y/", []), ("x/y/two.txt", Text("2")), ("x/y/z/three.txt", Text("3")), ("x/yy.txt", Text("4")));
        Assert.True(Extract(zip, new ExtractOptions { Paths = PathMode.Relative, BaseFolder = "x/y" }).IsSuccess);
        Assert.Equal(["two.txt", "x/yy.txt", "z/three.txt"], OutputFiles());
    }

    [Fact]
    public void A_top_folder_named_like_the_destination_is_not_repeated()
    {
        var options = new ExtractOptions { AvoidDuplicateRoot = true };
        Extract(CreateZip("a.zip", ("out/", []), ("out/one.txt", Text("1")), ("out/out/two.txt", Text("2"))), options);
        Assert.Equal(["one.txt", "out/two.txt"], OutputFiles());

        string other = Path.Combine(Root, "second", "out");
        Extract(CreateZip("b.zip", ("out/one.txt", Text("1")), ("top.txt", Text("2"))), options, other);
        Assert.True(File.Exists(Path.Combine(other, "out", "one.txt")));

        string third = Path.Combine(Root, "third", "out");
        Extract(CreateZip("c.zip", ("out", Text("a file"))), options, third);
        Assert.True(File.Exists(Path.Combine(third, "out")));
    }

    [Theory]
    [InlineData(PathMode.None)]
    [InlineData(PathMode.Relative)]
    public void Unsafe_paths_are_refused_in_every_mode(PathMode mode)
    {
        string zip = CreateZip("a.zip", ("../evil.txt", Text("x")), ("x/../../evil.txt", Text("x")));
        OperationSummary summary = Extract(zip, new ExtractOptions { Paths = mode, BaseFolder = ".." });
        Assert.All(summary.Issues, i => Assert.Equal(EntryStatus.UnsafePath, i.Status));
        Assert.Equal(2, summary.Issues.Count);
        Assert.Empty(OutputFiles());
    }

    [Fact]
    public void The_existing_file_can_be_renamed()
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "a.txt"), "old");
        Extract(CreateZip("a.zip", ("a.txt", Text("new"))), new ExtractOptions { Overwrite = OverwriteMode.RenameExisting });
        Assert.Equal("new", File.ReadAllText(Path.Combine(Output, "a.txt")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Output, "a (1).txt")));
    }

    [Fact]
    public void Asks_only_for_files_that_exist()
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "a.txt"), "old");
        File.WriteAllText(Path.Combine(Output, "b.txt"), "old");
        string zip = CreateZip("a.zip", ("a.txt", Text("new")), ("b.txt", Text("new")), ("c.txt", Text("new")));
        var asked = new List<string>();
        OperationSummary summary = Extract(zip, new ExtractOptions
        {
            Overwrite = OverwriteMode.Ask,
            Ask = q =>
            {
                asked.Add(q.Entry.Path);
                return q.Entry.Path == "a.txt" ? OverwriteMode.Overwrite : OverwriteMode.Skip;
            },
        });
        Assert.Equal(["a.txt", "b.txt"], asked);
        Assert.Equal(EntryStatus.AlreadyExists, Assert.Single(summary.Issues).Status);
        Assert.Equal(["new", "old", "new"], OutputFiles().Select(f => File.ReadAllText(Path.Combine(Output, f))));
        Assert.Throws<OperationCanceledException>(() => Extract(zip, new ExtractOptions { Overwrite = OverwriteMode.Ask, Ask = _ => null }));
        Assert.Equal(3, OutputFiles().Length);
    }
}