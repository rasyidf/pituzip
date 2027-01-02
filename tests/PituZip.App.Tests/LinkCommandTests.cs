using PituZip.CommandLine;
using PituZip.Engine;
using PituZip.Links;
using PituZip.Links.Tests;

namespace PituZip.App.Tests;

/// <summary>Commands that read an archive from a link.</summary>
public sealed class LinkCommandTests : AppTestBase
{
    private static readonly LinkOptions Quick = new() { Patience = TimeSpan.FromSeconds(2), Pauses = [TimeSpan.FromMilliseconds(5)] };

    private static (int Code, string Output, string Error) Run(params string[] arguments) => RunWith(null, arguments);

    private static (int Code, string Output, string Error) RunWith(string? password, params string[] arguments)
    {
        StringWriter output = new(), error = new();
        int code = new CommandLineApp(output, error, new PasswordSource(error, password is null ? null : () => password), false) { LinkOptions = Quick }
            .Run(arguments, TestContext.Current.CancellationToken);
        return (code, output.ToString(), error.ToString());
    }

    private byte[] Sample(string name)
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "src")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), "hello");
        File.WriteAllText(Path.Combine(folder, "b.txt"), "world");
        string path = Path.Combine(Root, name);
        Assert.Equal(0, Run("create", path, Path.Combine(folder, "a.txt"), Path.Combine(folder, "b.txt")).Code);
        return File.ReadAllBytes(path);
    }

    [Theory]
    [InlineData("zip", true)]
    [InlineData("7z", true)]
    [InlineData("tar.gz", true)]
    [InlineData("tar.zst", true)]
    [InlineData("zip", false)]
    [InlineData("tar.gz", false)]
    public void List_test_and_extract_take_links(string format, bool hasRanges)
    {
        using var server = new TestServer(Sample("x." + format)) { HasRanges = hasRanges };
        string link = server.Url("files/x." + format + "?token=1");
        (int code, string output, string error) = Run("list", "--names", link);
        Assert.Equal((0, "a.txt\nb.txt\n"), (code, output.ReplaceLineEndings("\n")));
        Assert.Equal(!hasRanges, error.Contains("cannot send parts"));
        Assert.Equal(0, Run("test", link).Code);

        Assert.Equal((0, ""), Run("extract", "--quiet", "--own-folder", "--output", Output, link) is var (c, _, e) ? (c, e) : default);
        Assert.Equal(["x/a.txt", "x/b.txt"], OutputFiles());
        Assert.Equal("hello", File.ReadAllText(Path.Combine(Output, "x", "a.txt")));
    }

    [Fact]
    public void One_file_and_a_search_work_too()
    {
        using var server = new TestServer(Sample("x.zip"));
        Assert.Equal(0, Run("extract", "--only", "b.txt", "--output", Output, server.Url("x.zip")).Code);
        Assert.Equal(["b.txt"], OutputFiles());
        Assert.Equal("a.txt", Run("search", server.Url("x.zip"), "hell").Output.Trim());
    }

    [Theory]
    [InlineData("encrypted.zip")]
    [InlineData("encrypted-names.7z")]
    public void Passwords_work_over_a_link(string name)
    {
        using var server = new TestServer(File.ReadAllBytes(Fixture(name)));
        Assert.Equal(0, RunWith(Password, "test", server.Url(name)).Code);
        Assert.NotEqual(0, RunWith("wrong", "test", server.Url(name)).Code);
    }

    [Fact]
    public void Other_commands_say_that_links_do_not_work()
    {
        using var server = new TestServer(Sample("x.zip"));
        foreach (string command in new[] { "create", "add", "delete", "convert", "rescue" })
        {
            (int code, _, string error) = Run(command, server.Url("x.zip"), Path.Combine(Root, "new.zip"));
            Assert.Equal(CommandLineApp.Failed, code);
            Assert.Contains("does not work with links", error);
        }

        Assert.Equal(0, server.Requests);
        Assert.False(File.Exists(Path.Combine(Root, "new.zip")));
    }

    [Fact]
    public void Problems_are_told_and_one_bad_link_does_not_stop_the_others()
    {
        using var good = new TestServer(Sample("x.zip"));
        using var bad = new TestServer([1]) { ContentType = "text/html" };
        (int code, _, string error) = Run("extract", "--output", Output, bad.Url("x.zip"), good.Url("x.zip"));
        Assert.Equal(CommandLineApp.Failed, code);
        Assert.Contains("web page", error);
        Assert.Equal(["a.txt", "b.txt"], OutputFiles());
    }

    [Fact]
    public void A_self_extracting_file_can_be_inspected_over_a_link()
    {
        using var server = new TestServer([.. File.ReadAllBytes(SelfExtractor.ModulePath!), .. Sample("x.7z")]);
        (int code, string output, _) = Run("inspect", server.Url("setup.exe"));
        Assert.Equal(0, code);
        Assert.Contains("Same as in 7-Zip 26.06", output);
    }
}