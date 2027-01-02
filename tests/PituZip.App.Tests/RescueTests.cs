using PituZip.CommandLine;
using PituZip.Engine;

namespace PituZip.App.Tests;

/// <summary>Saving the whole files of a damaged archive, in the window and on the command line.</summary>
public sealed class RescueTests : AppTestBase
{
    private string Create(string name, string format, string? password = null, bool hideNames = false)
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "src")).FullName;
        var random = new Random(1);
        foreach (string file in new[] { "a", "b", "c", "d" })
        {
            byte[] bytes = new byte[5000];
            random.NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(folder, file), bytes);
        }

        string path = Path.Combine(Root, name);
        SevenZipLibrary library = SevenZipLibrary.Load();
        library.Create(path, SourceScan.Run(Directory.GetFiles(folder).Order(), cancellationToken: TestContext.Current.CancellationToken).Items,
            new CreateOptions(library.Formats.Single(f => f.Name == format)) { Password = password, EncryptNames = hideNames },
            cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }

    private static string Change(string path, Func<byte[], byte[]> change)
    {
        File.WriteAllBytes(path, change(File.ReadAllBytes(path)));
        return path;
    }

    private static byte[] ChangeMiddle(byte[] bytes)
    {
        bytes[bytes.Length / 2] ^= 1;
        return bytes;
    }

    private static string[] NamesIn(string path, string? password = null)
    {
        using SevenZipArchive archive = SevenZipLibrary.Load().Open(path, password, TestContext.Current.CancellationToken);
        Assert.False(archive.HasErrors);
        Assert.Equal(password is not null, archive.IsEncrypted);
        archive.Password = password;
        Assert.True(archive.Test(cancellationToken: TestContext.Current.CancellationToken).IsSuccess);
        return [.. archive.Entries.Select(e => e.Path)];
    }

    [Fact]
    public async Task A_whole_archive_has_nothing_to_rescue()
    {
        await ViewModel.OpenPathAsync(Create("x.zip", "zip"));
        Assert.False(ViewModel.IsDamaged || ViewModel.RescueCommand.CanExecute(null));
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.False(ViewModel.IsDamaged);
    }

    [Fact]
    public async Task An_archive_that_was_cut_short_can_be_rescued_at_once()
    {
        string path = Change(Create("x.zip", "zip"), b => b[..(b.Length / 2)]);
        byte[] before = File.ReadAllBytes(path);
        await ViewModel.OpenPathAsync(path);
        Assert.True(ViewModel.IsDamaged && ViewModel.RescueCommand.CanExecute(null));
        await ViewModel.RescueCommand.ExecuteAsync(null);

        Assert.Equal(["a", "b"], NamesIn(Path.Combine(Root, "x (rescued).zip")));
        Assert.Contains("may be missing", Assert.Single(Dialogs.Messages));
        Assert.StartsWith("c: ", Assert.Single(Dialogs.LastDetails));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Empty(Dialogs.Trashed);

        await ViewModel.RescueCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(Root, "x (rescued) (2).zip")));
    }

    [Theory]
    [InlineData("7z", null, false)]
    [InlineData("7z", Password, true)]
    [InlineData("zip", Password, false)]
    public async Task Damage_found_by_a_test_is_offered_to_rescue(string format, string? password, bool hideNames)
    {
        string path = Change(Create("x." + format, format, password, hideNames), ChangeMiddle);
        if (password is not null)
        {
            Dialogs.Passwords.Enqueue(password);
            Dialogs.Passwords.Enqueue(null);
            Dialogs.Passwords.Enqueue(password);
        }

        await ViewModel.OpenPathAsync(path);
        Assert.False(ViewModel.IsDamaged);
        Dialogs.Rescue = true;
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Equal(1, Dialogs.RescueOffers);
        Assert.Equal(3, NamesIn(Path.Combine(Root, $"x (rescued).{format}"), password).Length);
    }

    [Fact]
    public async Task What_was_encrypted_around_does_not_end_up_in_the_open()
    {
        string inner = Change(Create("in.zip", "zip"), b => b[..(b.Length / 2)]);
        string outer = Path.Combine(Root, "out.7z");
        SevenZipLibrary library = SevenZipLibrary.Load();
        library.Create(outer, SourceScan.Run([inner], cancellationToken: TestContext.Current.CancellationToken).Items,
            new CreateOptions(library.Formats.Single(f => f.Name == "7z")) { Password = Password }, cancellationToken: TestContext.Current.CancellationToken);
        Dialogs.Passwords.Enqueue(Password);
        await ViewModel.OpenPathAsync(outer);
        await ViewModel.OpenItemCommand.ExecuteAsync(ViewModel.Items[0]);
        Assert.True(ViewModel.IsNested && ViewModel.IsDamaged);
        Assert.False(ViewModel.RescueCommand.CanExecute(null));
    }

    [Fact]
    public async Task Nothing_is_written_if_no_file_is_whole()
    {
        string path = Change(Create("x.tar", "tar"), b => b[..2000]);
        await ViewModel.OpenPathAsync(path);
        await ViewModel.RescueCommand.ExecuteAsync(null);
        Assert.Contains("nothing to save", Assert.Single(Dialogs.Messages));
        Assert.Empty(Directory.GetFiles(Root, "*rescued*"));
        Assert.Empty(Directory.GetDirectories(Root, "*.7zpart"));
    }

    [Theory]
    [InlineData("x.zip", "zip", "new.zip", 2)]
    [InlineData("x.tar", "tar", "new.tar.gz", 1)]
    [InlineData("x.7z", "7z", "new.zip", 3)]
    public void The_command_line_can_do_it_too(string name, string format, string target, int expected)
    {
        string path = Change(Create(name, format), format == "7z" ? ChangeMiddle : b => b[..(b.Length / 2)]);
        StringWriter error = new();
        string created = Path.Combine(Root, target);
        int code = new CommandLineApp(new StringWriter(), error, new PasswordSource(error, null), false)
            .Run(["rescue", path, created], TestContext.Current.CancellationToken);
        Assert.Equal(CommandLineApp.Incomplete, code);
        Assert.NotEmpty(error.ToString());
        Assert.True(CommandLineApp.IsCommand(["rescue"]));
        Assert.True(File.Exists(created), error.ToString());
        if (!target.EndsWith(".gz", StringComparison.Ordinal))
        {
            Assert.Equal(expected, NamesIn(created).Length);
        }
    }
}