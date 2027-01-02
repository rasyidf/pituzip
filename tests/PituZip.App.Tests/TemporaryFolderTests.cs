using System.Text;

using PituZip.Engine;

namespace PituZip.App.Tests;

/// <summary>Temporary copies: what a crash left behind goes, what is in use stays.</summary>
public sealed class TemporaryFolderTests : AppTestBase
{
    [Fact]
    public void Leftovers_go_and_folders_in_use_stay()
    {
        // What a crash leaves: a folder whose lock file is not open any more.
        string crashed;
        using (var used = new TemporaryFolder(Root))
        {
            crashed = Path.Combine(Root, "pituzip-crashed");
            CopyWithoutLock(used.FullPath, crashed);
            Directory.CreateDirectory(Path.Combine(crashed, "inner"));
            File.WriteAllText(Path.Combine(crashed, "inner", "secret.txt"), "x");
            File.WriteAllText(Path.Combine(used.CreateSubfolder(), "a.txt"), "x");

            Assert.Equal(1, TemporaryFolder.DeleteLeftovers(Root));
            Assert.False(Directory.Exists(crashed));
            Assert.Single(Directory.GetDirectories(used.FullPath));
        }

        Assert.Empty(Directory.GetDirectories(Root, "pituzip-*"));
    }

    [Fact]
    public async Task A_file_that_is_in_use_for_a_moment_is_still_deleted()
    {
        var folder = new TemporaryFolder(Root);
        string inner = folder.CreateSubfolder();
        string secret = Path.Combine(inner, "secret.txt");
        await File.WriteAllTextAsync(secret, "x", TestContext.Current.CancellationToken);

        // Such as a virus scanner on Windows. Elsewhere an open file can be deleted, so the folder is made read-only.
        Action release;
        if (OperatingSystem.IsWindows())
        {
            FileStream open = File.OpenRead(secret);
            release = open.Dispose;
        }
        else
        {
            File.SetUnixFileMode(inner, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            release = () =>
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(inner, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            };
        }

        // On its own thread: on a busy computer, the thread pool may only start a task after all attempts to delete are over.
        var later = new Thread(() =>
        {
            Thread.Sleep(150);
            release();
        });
        later.Start();
        folder.Dispose();
        later.Join();
        Assert.False(Directory.Exists(folder.FullPath));
    }

    [Fact]
    public void Folders_of_others_and_links_are_left_alone()
    {
        string unknown = Directory.CreateDirectory(Path.Combine(Root, "pituzip-notes")).FullName;
        File.WriteAllText(Path.Combine(unknown, "mine.txt"), "x");
        Assert.Equal(0, TemporaryFolder.DeleteLeftovers(Root));
        Assert.True(File.Exists(Path.Combine(unknown, "mine.txt")));

        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // Someone else could make a link like this in a shared folder, to have this user's files deleted.
        string target = Path.Combine(Root, "documents");
        CopyWithoutLock(null, target);
        string inner = Directory.CreateDirectory(Path.Combine(target, "inner")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(Root, "pituzip-link"), target);
        string open = Path.Combine(Root, "pituzip-open");
        CopyWithoutLock(null, open);
        File.SetUnixFileMode(open, File.GetUnixFileMode(open) | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

        Assert.Equal(0, TemporaryFolder.DeleteLeftovers(Root));
        Assert.True(Directory.Exists(inner));
        Assert.True(Directory.Exists(open));
    }

    [Fact]
    public async Task A_program_is_unpacked_with_everything_around_it()
    {
        await ViewModel.OpenPathAsync(CreateZip("tool.zip",
            ("tool/run.exe", Encoding.UTF8.GetBytes("x")), ("tool/lib/data.txt", Encoding.UTF8.GetBytes("d")), ("notes.txt", Encoding.UTF8.GetBytes("n"))));
        ViewModel.NavigateCommand.Execute(ViewModel.Items.Single(i => i.Name == "tool"));
        ViewModel.SelectedItems = [ViewModel.Items.Single(i => i.Name == "run.exe")];
        await ViewModel.OpenInDefaultAppCommand.ExecuteAsync(null);

        string opened = Assert.Single(Dialogs.OpenedFiles);
        Assert.Equal("run.exe", Path.GetFileName(opened));
        Assert.Equal("d", File.ReadAllText(Path.Combine(Path.GetDirectoryName(opened)!, "lib", "data.txt")));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(opened)!, "..", "notes.txt")));

        ViewModel.Dispose();
        Assert.False(File.Exists(opened));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unsafe_path_never_opens_a_file_elsewhere(bool absolute)
    {
        string victim = Path.Combine(Root, "victim.exe");
        File.WriteAllText(victim, "x");
        string path = absolute ? victim : "../" + string.Concat(Enumerable.Repeat("../", 20)) + victim.TrimStart('/');
        await ViewModel.OpenPathAsync(CreateZip("bad.zip", (path, Encoding.UTF8.GetBytes("bad")), ("a.txt", Encoding.UTF8.GetBytes("a"))));
        ViewModel.ToggleFlatCommand.Execute(null);
        ViewModel.SelectedItems = [ViewModel.Items.Single(i => i.Name == "victim.exe")];
        await ViewModel.OpenInDefaultAppCommand.ExecuteAsync(null);

        Assert.Single(Dialogs.Confirmations);
        Assert.Empty(Dialogs.OpenedFiles);
        Assert.Equal("x", File.ReadAllText(victim));
    }

    private static void CopyWithoutLock(string? source, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(target);
        }
        else
        {
            Directory.CreateDirectory(target, source is null
                ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute : File.GetUnixFileMode(source));
        }

        File.WriteAllText(Path.Combine(target, ".lock"), string.Empty);
    }
}