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
    [InlineData("delete", true)]
    [InlineData("convert", true)]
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
    [InlineData("a.tar.zst")]
    [InlineData("a.tzst")]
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
    public void Searches_in_files()
    {
        string archive = CreateZip("a.zip", ("docs/a.txt", "a Needle"u8.ToArray()), ("b.md", "needle"u8.ToArray()), ("c.bin", [0, 1, 0]));
        Assert.Equal(0, Run("search", archive, "needle"));
        Assert.Equal(["b.md", "docs/a.txt"], _output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        Assert.Contains("1 item without text", _error.ToString());

        _output.GetStringBuilder().Clear();
        Assert.Equal(0, Run("search", archive, "needle", "--case", "--only", "*.txt"));
        Assert.Empty(_output.ToString());
        Assert.Equal(CommandLineApp.Failed, Run("search", archive));
    }

    [Fact]
    public void Extracts_only_what_fits()
    {
        string archive = CreateZip("a.zip", ("docs/a.txt", [1]), ("docs/b.jpg", [2]), ("other/c.txt", [3]));

        Assert.Equal(0, Run("extract", archive, "--only", "docs/", "--output=" + Output));
        Assert.Equal(["docs/a.txt", "docs/b.jpg"], OutputFiles());

        Assert.Equal(CommandLineApp.Failed, Run("extract", archive, "--only=*.png", "-o", Output));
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
    public void Extracts_several_archives_even_if_one_fails()
    {
        string first = CreateZip("a.zip", ("one.txt", [1]));
        string broken = Path.Combine(Root, "broken.zip");
        File.WriteAllText(broken, "not an archive");
        string second = CreateZip("b.zip", ("two.txt", [2]));

        Assert.Equal(CommandLineApp.Failed, Run("extract", first, broken, second, "-o", Output));
        Assert.Equal(["one.txt", "two.txt"], OutputFiles());
        Assert.Contains("broken.zip", _error.ToString());
    }

    [Fact]
    public void Gives_each_archive_its_own_folder()
    {
        string first = CreateZip("a.zip", ("a/one.txt", [1]), ("a/two.txt", [2]));
        string second = CreateZip("b.zip", ("one.txt", [1]));
        string other = Directory.CreateDirectory(Path.Combine(Root, "other")).FullName;
        string same = Path.Combine(other, "a.zip");
        File.Copy(second, same);

        Assert.Equal(0, Run("extract", first, second, same, "-o", Output, "--own-folder"));
        Assert.Equal(["a (2)/one.txt", "a/one.txt", "a/two.txt", "b/one.txt"], OutputFiles());
    }

    [Theory]
    [InlineData("docs", "other.txt")]
    [InlineData("docs/sub/", "docs/a.txt", "other.txt")]
    [InlineData("*.txt", "docs/sub/c.jpg")]
    [InlineData("docs/*.jpg", "docs/a.txt", "other.txt")]
    public void Deletes_what_fits(string pattern, params string[] left)
    {
        string archive = CreateZip("a.zip", ("docs/a.txt", [1]), ("docs/sub/c.jpg", [2]), ("other.txt", [3]));

        Assert.Equal(0, Run("delete", archive, pattern, "--dry-run"));
        Assert.NotEmpty(_output.ToString());
        Assert.Equal(3, Names(archive).Length);

        Assert.Equal(0, Run("delete", archive, pattern));
        Assert.Equal(left, Names(archive));
    }

    [Fact]
    public void Deletes_empty_folders_too()
    {
        string archive = Path.Combine(Root, "a.7z");
        Assert.Equal(0, Run("create", archive, CreateFolder(), CreateZip("b.zip")));

        Assert.Equal(0, Run("delete", archive, "docs"));
        Assert.Equal(["b.zip"], Names(archive));
    }

    [Theory]
    [InlineData("missing.txt")]
    [InlineData("OTHER.txt")]
    public void Deletes_nothing_if_one_name_fits_nothing(string wrong)
    {
        string archive = CreateZip("a.zip", ("docs/a.txt", [1]), ("other.txt", [3]));

        Assert.Equal(CommandLineApp.Failed, Run("delete", archive, "docs", wrong));
        Assert.Contains(wrong, _error.ToString());
        Assert.Equal(2, Names(archive).Length);
    }

    [Theory]
    [InlineData("a.zip", "b.7z")]
    [InlineData("a.zip", "b.tar.gz")]
    [InlineData("a.tar.xz", "b.zip")]
    public void Converts(string from, string to)
    {
        string source = Path.Combine(Root, from);
        string target = Path.Combine(Root, to);
        Assert.Equal(0, Run("create", source, CreateFolder()));

        Assert.Equal(0, Run("convert", source, target));
        Assert.Equal(Names(source).Order(StringComparer.Ordinal), Names(target).Order(StringComparer.Ordinal));
        Assert.Equal(0, Run("test", target));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Root, "*.7zpart"));

        Assert.Equal(CommandLineApp.Failed, Run("convert", source, target));
        Assert.Equal(0, Run("convert", source, target, "--overwrite"));
    }

    [Fact]
    public void Converts_to_another_password_and_not_to_none_by_accident()
    {
        string source = Path.Combine(Root, "a.zip");
        string target = Path.Combine(Root, "b.7z");
        Enqueue(Password, Password);
        Assert.Equal(0, Run("create", source, CreateFolder(), "-p"));

        Assert.Equal(CommandLineApp.Failed, Run("convert", source, target));
        Assert.Contains("--no-password", _error.ToString());
        Assert.False(File.Exists(target));

        Enqueue(Password, "new", "new");
        Assert.Equal(0, Run("convert", source, target, "-p"));
        Enqueue("new");
        Assert.Equal(0, Run("test", target));

        Enqueue(Password);
        Assert.Equal(0, Run("convert", source, target, "--no-password", "--overwrite"));
        Assert.Equal(0, Run("test", target));
        Assert.Empty(_answers);
    }

    [Fact]
    public void Does_not_convert_a_damaged_archive_or_one_to_itself()
    {
        string source = CreateZip("a.zip", ("a.bin", new byte[1000]));
        Assert.Equal(CommandLineApp.Failed, Run("convert", source, source, "--overwrite"));

        byte[] content = File.ReadAllBytes(source);
        content[500] ^= 1;
        File.WriteAllBytes(source, content);
        Assert.Equal(CommandLineApp.Failed, Run("convert", source, Path.Combine(Root, "b.7z")));
        Assert.Equal(content, File.ReadAllBytes(source));
        Assert.Equal([source], Directory.EnumerateFiles(Root));
    }

    [Fact]
    public void Names_what_a_new_format_cannot_hold()
    {
        string folder = CreateFolder();
        File.CreateSymbolicLink(Path.Combine(folder, "link"), "notes.md");
        string source = Path.Combine(Root, "a.7z");
        Assert.Equal(0, Run("create", source, folder));

        Assert.Equal(CommandLineApp.Failed, Run("convert", source, Path.Combine(Root, "b.wim")));
        Assert.StartsWith("docs/link: ", _error.ToString().Replace('\\', '/'));
        Assert.False(File.Exists(Path.Combine(Root, "b.wim")));
    }

    [Fact]
    public void Finds_files_where_the_shell_does_not()
    {
        string first = CreateZip("a.zip"), second = CreateZip("b.zip");
        string missing = Path.Combine(Root, "*.rar");

        Assert.Equal([first, second, missing, "c.zip"], Arguments.FindFiles([Path.Combine(Root, "*.zip"), missing, "c.zip"]));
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
    [InlineData("delete", "a.zip")]
    [InlineData("convert", "a.zip")]
    [InlineData("convert", "missing.zip", "b.7z")]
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

    private string[] Names(string archive)
    {
        Assert.Equal(0, Run("list", "--names", archive));
        return [.. _output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Where(n => !n.EndsWith('/'))];
    }

    private void Enqueue(params string[] answers) => Array.ForEach(answers, _answers.Enqueue);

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