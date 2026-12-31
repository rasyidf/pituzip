using PituZip.CommandLine;

namespace PituZip.App.Tests;

public sealed class CommandLineTests : AppTestBase
{
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly Queue<string> _answers = new();

    [Theory]
    [InlineData("list", true)]
    [InlineData("extract", true)]
    [InlineData("--version", true)]
    [InlineData("--extract-here", false)]
    [InlineData("--compress", false)]
    [InlineData("photos.7z", false)]
    [InlineData("./extract", false)]
    public void Tells_commands_from_what_the_window_opens(string first, bool expected) =>
        Assert.Equal(expected, CommandLineApp.IsCommand([first, "a.zip"]));

    [Fact]
    public void Nothing_opens_the_window() => Assert.False(CommandLineApp.IsCommand([]));

    [Theory]
    [InlineData("a.7z")]
    [InlineData("a.zip")]
    [InlineData("a.tar")]
    [InlineData("a.tar.gz")]
    [InlineData("a.tgz")]
    [InlineData("a.tar.xz")]
    public void Creates_tests_lists_and_extracts(string name)
    {
        string archive = Path.Combine(Root, name);

        Assert.Equal(0, Run("create", archive, CreateFolder()));
        Assert.Equal(0, Run("test", archive));
        Assert.Equal(0, Run("list", "--names", archive));
        Assert.Contains("docs/notes.md", _output.ToString());
        Assert.Equal(0, Run("extract", archive, "-o", Output));

        Assert.Equal(["docs/notes.md", "docs/photo.jpg"], OutputFiles());
        Assert.Empty(_error.ToString());
    }

    [Fact]
    public void Extracts_only_what_fits()
    {
        string archive = CreateZip("a.zip", ("docs/a.txt", [1]), ("docs/b.jpg", [2]), ("other/c.txt", [3]));

        Assert.Equal(0, Run("extract", archive, "docs/", "--output=" + Output));
        Assert.Equal(["docs/a.txt", "docs/b.jpg"], OutputFiles());

        Assert.Equal(CommandLineApp.Failed, Run("extract", archive, "*.png", "-o", Output));
    }

    [Fact]
    public void Keeps_files_that_exist_unless_told_otherwise()
    {
        string archive = CreateZip("a.zip", ("a.txt", [1]));
        Directory.CreateDirectory(Output);
        string file = Path.Combine(Output, "a.txt");
        File.WriteAllBytes(file, [9]);

        Assert.Equal(CommandLineApp.Incomplete, Run("extract", archive, "-o", Output));
        Assert.Contains("a.txt", _error.ToString());
        Assert.Equal([9], File.ReadAllBytes(file));

        Assert.Equal(0, Run("extract", archive, "-o", Output, "--rename"));
        Assert.Equal(2, OutputFiles().Length);
        Assert.Equal([9], File.ReadAllBytes(file));

        Assert.Equal(0, Run("extract", archive, "-o", Output, "--overwrite"));
        Assert.Equal([1], File.ReadAllBytes(file));
    }

    [Fact]
    public void Does_not_replace_an_archive_unless_told_to()
    {
        string archive = CreateZip("a.zip", ("old.txt", [1]));
        string folder = CreateFolder();

        Assert.Equal(CommandLineApp.Failed, Run("create", archive, folder));
        Assert.Contains("--overwrite", _error.ToString());
        Assert.Equal(0, Run("create", archive, folder, "--overwrite"));
        Assert.Equal(0, Run("list", "--names", archive));
        Assert.DoesNotContain("old.txt", _output.ToString());
    }

    [Theory]
    [InlineData("a.7z", "--hide-names")]
    [InlineData("a.zip", "--password")]
    public void Asks_twice_for_a_new_password_and_once_to_open(string name, string option)
    {
        string archive = Path.Combine(Root, name);
        _answers.Enqueue(Password);
        _answers.Enqueue(Password);
        Assert.Equal(0, Run("create", archive, CreateFolder(), option));

        _answers.Enqueue(Password);
        Assert.Equal(0, Run("extract", archive, "-o", Output));
        Assert.Equal(2, OutputFiles().Length);

        _answers.Enqueue("wrong");
        Assert.NotEqual(0, Run("test", archive));
        Assert.Empty(_answers);
        Assert.DoesNotContain(Password, _output.ToString() + _error);
    }

    [Fact]
    public void Creates_nothing_if_the_passwords_are_different()
    {
        string archive = Path.Combine(Root, "a.7z");
        _answers.Enqueue(Password);
        _answers.Enqueue("other");

        Assert.Equal(CommandLineApp.Failed, Run("create", archive, CreateFolder(), "-p"));
        Assert.False(File.Exists(archive));
    }

    [Theory]
    [InlineData("-psecret")]
    [InlineData("--password=secret")]
    public void Does_not_repeat_a_password_from_the_command(string option)
    {
        Assert.Equal(CommandLineApp.Failed, Run("extract", "a.zip", option));
        Assert.Contains(PasswordSource.Variable, _error.ToString());
        Assert.DoesNotContain("secret", _error.ToString());
    }

    [Fact]
    public void Adds_to_an_archive()
    {
        string archive = CreateZip("a.zip", ("old.txt", [1]));

        Assert.Equal(0, Run("add", archive, CreateFolder()));
        Assert.Equal(0, Run("list", "--names", archive));
        Assert.Contains("old.txt", _output.ToString());
        Assert.Contains("docs/photo.jpg", _output.ToString());
    }

    [Fact]
    public void Finds_damage()
    {
        string archive = CreateZip("a.zip", ("a.bin", new byte[1000]));
        byte[] content = File.ReadAllBytes(archive);
        content[500] ^= 1;
        File.WriteAllBytes(archive, content);

        Assert.Equal(CommandLineApp.Incomplete, Run("test", archive));
        Assert.Contains("a.bin", _error.ToString());
    }

    [Theory]
    [InlineData("list")]
    [InlineData("list", "a.zip", "b.zip")]
    [InlineData("extract", "a.zip", "--unknown")]
    [InlineData("extract", "a.zip", "--output")]
    [InlineData("extract", "a.zip", "--password")]
    [InlineData("extract", "missing.zip")]
    [InlineData("create", "a.7z")]
    [InlineData("create", "a.7z", "missing.txt")]
    public void Explains_what_is_wrong(params string[] arguments)
    {
        Assert.Equal(CommandLineApp.Failed, Run(arguments));
        Assert.StartsWith("pituzip: ", _error.ToString());
        Assert.Empty(_output.ToString());
    }

    [Theory]
    [InlineData("a.rar")]
    [InlineData("a.gz")]
    [InlineData("a.tar.gz", "--password")]
    [InlineData("a.zip", "--hide-names")]
    [InlineData("a.zip", "--level", "best")]
    public void Refuses_what_a_format_cannot_do(string name, params string[] options)
    {
        string archive = Path.Combine(Root, name);
        Assert.Equal(CommandLineApp.Failed, Run(["create", archive, CreateFolder(), .. options]));
        Assert.False(File.Exists(archive));
    }

    [Fact]
    public void Stops_and_leaves_nothing_behind()
    {
        string archive = Path.Combine(Root, "a.7z");
        string folder = CreateFolder();

        Assert.Equal(CommandLineApp.Cancelled, Create().Run(["create", archive, folder], new CancellationToken(canceled: true)));
        Assert.False(File.Exists(archive));
    }

    private int Run(params string[] arguments)
    {
        _output.GetStringBuilder().Clear();
        _error.GetStringBuilder().Clear();
        return Create().Run(arguments);
    }

    private CommandLineApp Create() => new(_output, _error, new PasswordSource(TextWriter.Null, _answers.Dequeue), isTerminal: false);

    private string CreateFolder()
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "docs")).FullName;
        File.WriteAllText(Path.Combine(folder, "notes.md"), "notes");
        File.WriteAllBytes(Path.Combine(folder, "photo.jpg"), new byte[5000]);
        return folder;
    }
}