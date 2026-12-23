using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.Tests;

public sealed class EditingTests : AppTestBase
{
    private string Copy(string fixture)
    {
        string path = Path.Combine(Root, fixture);
        File.Copy(Fixture(fixture), path);
        return path;
    }

    private string WriteFile(string name, string content)
    {
        string path = Path.Combine(Root, "files", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private ArchiveNode Item(string name) => ViewModel.Items.Single(i => i.Name == name);

    private async Task OpenDocsAsync(string fixture, string? password = null)
    {
        if (password is not null)
        {
            Dialogs.Passwords.Enqueue(password);
        }

        await ViewModel.OpenPathAsync(Copy(fixture));
        ViewModel.NavigateCommand.Execute(Item("docs"));
    }

    [Fact]
    public async Task Creates_an_archive_and_opens_it()
    {
        Dialogs.PathsToPick = [WriteFile("a.txt", "a"), WriteFile("b.txt", "b")];
        string path = Path.Combine(Root, "sub", "new.7z");
        Dialogs.Compress = new CompressRequest(path, "7z", CompressionStrength.Fast, Password, EncryptNames: true);
        await ViewModel.NewFromFilesCommand.ExecuteAsync(null);

        Assert.Equal(Path.Combine(Root, "files", "files"), Dialogs.SuggestedArchive);
        Assert.StartsWith("new.7z", ViewModel.Title);
        Assert.Equal(["a.txt", "b.txt"], ViewModel.Items.Select(i => i.Name));
        Assert.Equal("Compressed 2 items into new.7z", ViewModel.Status);
        Assert.Empty(Dialogs.PasswordPrompts);

        Dialogs.Confirm = false;
        byte[] before = File.ReadAllBytes(path);
        await ViewModel.NewFromFilesCommand.ExecuteAsync(null);
        Assert.Contains("already exists", Assert.Single(Dialogs.Confirmations));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Dropping_files_without_an_archive_offers_to_compress()
    {
        Assert.Equal("Create a new archive", ViewModel.DropActionText);
        await ViewModel.AddOrCompressAsync([WriteFile("report.txt", "a")]);
        Assert.Equal(Path.Combine(Root, "files", "report"), Dialogs.SuggestedArchive);
        Assert.False(ViewModel.HasArchive);
    }

    [Fact]
    public async Task Adds_to_the_current_folder_and_stays_there()
    {
        await OpenDocsAsync("plain.7z");
        Assert.Equal("Add to docs", ViewModel.DropActionText);
        Dialogs.PathsToPick = [WriteFile("extra.txt", "extra")];
        await ViewModel.AddFilesCommand.ExecuteAsync(null);

        Assert.Equal("docs", ViewModel.CurrentFolder!.FullPath);
        Assert.Equal("docs/extra.txt", Item("extra.txt").FullPath);
        Assert.Equal("Added 1 item", ViewModel.Status);
        Assert.Empty(Dialogs.Confirmations);
    }

    [Fact]
    public async Task Asks_before_replacing_files()
    {
        await OpenDocsAsync("plain.7z");
        Dialogs.PathsToPick = [WriteFile("hello.txt", "changed content")];
        Dialogs.Confirm = false;
        await ViewModel.AddFilesCommand.ExecuteAsync(null);
        Assert.Contains("1 file in the archive will be replaced", Assert.Single(Dialogs.Confirmations));
        Assert.Equal(6, Item("hello.txt").Size);

        Dialogs.Confirm = true;
        await ViewModel.AddFilesCommand.ExecuteAsync(null);
        Assert.Equal(15, Item("hello.txt").Size);
    }

    [Fact]
    public async Task Renames_files_and_whole_folders()
    {
        await OpenDocsAsync("plain.7z");
        ViewModel.SelectedItems = [Item("hello.txt")];
        Dialogs.NewName = "run.sh";
        await ViewModel.RenameCommand.ExecuteAsync(null);
        Assert.Contains("already has an item", Assert.Single(Dialogs.Messages));

        Dialogs.NewName = "bye.txt";
        await ViewModel.RenameCommand.ExecuteAsync(null);
        Assert.Contains(ViewModel.Items, i => i.Name == "bye.txt");

        ViewModel.UpCommand.Execute(null);
        ViewModel.SelectedItems = [Item("docs")];
        Dialogs.NewName = "papers";
        await ViewModel.RenameCommand.ExecuteAsync(null);
        Assert.Equal("Renamed docs to papers", ViewModel.Status);
        ViewModel.NavigateCommand.Execute(Assert.Single(ViewModel.Items));
        Assert.Equal("papers/bye.txt", Item("bye.txt").FullPath);
        Assert.Equal(5, ViewModel.Items.Count);
    }

    [Fact]
    public async Task Deletes_after_confirmation()
    {
        await OpenDocsAsync("plain.7z");
        Assert.False(ViewModel.DeleteCommand.CanExecute(null));
        ViewModel.SelectedItems = [Item("hello.txt"), Item("empty-dir")];
        Dialogs.Confirm = false;
        await ViewModel.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(5, ViewModel.Items.Count);

        Dialogs.Confirm = true;
        await ViewModel.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(3, ViewModel.Items.Count);
        Assert.Equal("Deleted 2 items", ViewModel.Status);
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.StartsWith("Tested 4 items, no problems", ViewModel.Status);
    }

    [Fact]
    public async Task Editing_an_encrypted_archive_asks_until_the_password_is_right()
    {
        await OpenDocsAsync("encrypted.zip");
        Dialogs.PathsToPick = [WriteFile("extra.txt", "extra")];
        Dialogs.Passwords.Enqueue(null);
        await ViewModel.AddFilesCommand.ExecuteAsync(null);
        Assert.DoesNotContain(ViewModel.Items, i => i.Name == "extra.txt");

        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(Password);
        await ViewModel.AddFilesCommand.ExecuteAsync(null);
        Assert.Equal([false, false, true], Dialogs.PasswordPrompts);
        Assert.True(Item("extra.txt").IsEncrypted);
    }

    [Fact]
    public async Task Hidden_names_stay_hidden_without_asking_again()
    {
        await OpenDocsAsync("encrypted-names.7z", Password);
        ViewModel.SelectedItems = [Item("hello.txt")];
        await ViewModel.DeleteCommand.ExecuteAsync(null);
        Assert.Single(Dialogs.PasswordPrompts);
        Assert.Equal("docs", ViewModel.CurrentFolder!.Name);
        Assert.Equal(4, ViewModel.Items.Count);

        Dialogs.Passwords.Enqueue(null);
        await ViewModel.OpenPathAsync(Path.Combine(Root, "encrypted-names.7z"));
        Assert.Equal(2, Dialogs.PasswordPrompts.Count);
    }

    [Fact]
    public async Task A_failed_edit_keeps_the_archive_open()
    {
        string tar = Path.Combine(Root, "a.tar");
        Dialogs.PathsToPick = [WriteFile("a.txt", "a")];
        Dialogs.Compress = new CompressRequest(tar, "tar", CompressionStrength.Normal, null, false);
        await ViewModel.NewFromFilesCommand.ExecuteAsync(null);
        ViewModel.SelectedItems = [Item("a.txt")];
        await ViewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Contains("cannot be empty", Assert.Single(Dialogs.Messages));
        Assert.True(ViewModel.CanEdit);
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.StartsWith("Tested 1 item", ViewModel.Status);
    }

    [Fact]
    public async Task Read_only_formats_cannot_be_edited()
    {
        string path = Path.Combine(Root, "a.gz");
        using (var gzip = new System.IO.Compression.GZipStream(File.Create(path), System.IO.Compression.CompressionLevel.Fastest))
        {
            gzip.Write([1, 2, 3]);
        }

        await ViewModel.OpenPathAsync(path);
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        Assert.False(ViewModel.CanEdit);
        Assert.False(ViewModel.DeleteCommand.CanExecute(null));
        Assert.Equal("Create a new archive", ViewModel.DropActionText);
        Assert.Contains("only be read", ViewModel.EditTip);
    }

    [Fact]
    public async Task Nothing_to_add_is_explained()
    {
        await OpenDocsAsync("plain.7z");
        Dialogs.PathsToPick = [Path.Combine(Root, "missing.txt")];
        await ViewModel.AddFilesCommand.ExecuteAsync(null);
        Assert.Contains("could not be read", Assert.Single(Dialogs.LastDetails));
    }
}