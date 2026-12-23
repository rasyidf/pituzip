using System.Text;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.App.ViewModels;
using SevenZip.Engine;

namespace SevenZip.App.Tests;

public sealed class MainWindowViewModelTests : AppTestBase
{
    [Fact]
    public async Task Opens_and_browses()
    {
        Dialogs.ArchiveToPick = Fixture("plain.7z");
        Assert.False(ViewModel.ExtractCommand.CanExecute(null));
        await ViewModel.OpenCommand.ExecuteAsync(null);

        Assert.True(ViewModel.HasArchive);
        Assert.StartsWith("plain.7z", ViewModel.Title);
        ArchiveNode docs = Assert.Single(ViewModel.Items);
        Assert.False(ViewModel.UpCommand.CanExecute(null));

        ViewModel.NavigateCommand.Execute(docs);
        Assert.Equal(["plain.7z", "docs"], ViewModel.Breadcrumbs.Select(b => b.Name));
        Assert.Equal("empty-dir", ViewModel.Items[0].Name);
        ViewModel.NavigateCommand.Execute(ViewModel.Items[0]);
        Assert.True(ViewModel.IsFolderEmpty);

        ViewModel.UpCommand.Execute(null);
        ViewModel.NavigateCommand.Execute(ViewModel.Items.First(i => !i.IsDirectory));
        Assert.Same(docs, ViewModel.CurrentFolder);
    }

    [Fact]
    public async Task Failed_open_keeps_the_current_archive()
    {
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        string bad = Path.Combine(Root, "bad.7z");
        File.WriteAllText(bad, "nope");
        await ViewModel.OpenPathAsync(bad);
        await ViewModel.OpenPathAsync(Root);

        Assert.Equal(2, Dialogs.Messages.Count);
        Assert.StartsWith("plain.7z", ViewModel.Title);
        Assert.False(ViewModel.IsBusy);
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.StartsWith("Tested 6 items, no problems", ViewModel.Status);
    }

    [Fact]
    public async Task Missing_engine_is_shown_as_a_message()
    {
        using var viewModel = new MainWindowViewModel(Dialogs,
            new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load(Path.Combine(Root, "none"))), Start, Settings);
        await viewModel.OpenPathAsync(Fixture("plain.7z"));
        Assert.Contains("engine not found", Assert.Single(Dialogs.Messages));
    }

    [Fact]
    public async Task Extracts_everything_or_only_the_selection()
    {
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        ViewModel.NavigateCommand.Execute(ViewModel.Items[0]);
        ViewModel.SelectedItems = [ViewModel.Items.Single(i => i.Name == "hello.txt")];
        Assert.Equal("Extract selected (1)", ViewModel.ExtractLabel);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.ExtractCommand.ExecuteAsync(null);

        Assert.Equal(Fixture("plain"), Dialogs.SuggestedDestination);
        Assert.Equal(["docs/hello.txt"], OutputFiles());
        Assert.StartsWith("Extracted 1 item to", ViewModel.Status);

        ViewModel.SelectedItems = [];
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(4, OutputFiles().Length);
        Assert.Contains("already exists", Assert.Single(Dialogs.LastDetails));
    }

    [Fact]
    public async Task Cancelling_the_extract_dialog_does_nothing()
    {
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Messages);
        Assert.False(ViewModel.IsBusy);
    }

    [Theory]
    [InlineData("encrypted.7z")]
    [InlineData("encrypted.zip")]
    public async Task Asks_again_after_a_wrong_password_and_finishes_cleanly(string fixture)
    {
        await ViewModel.OpenPathAsync(Fixture(fixture));
        Assert.Empty(Dialogs.PasswordPrompts);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(Password);
        await ViewModel.ExtractCommand.ExecuteAsync(null);

        Assert.Equal([false, true], Dialogs.PasswordPrompts);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal(4, OutputFiles().Length);
        Assert.StartsWith("Extracted 6 items", ViewModel.Status);

        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Equal(2, Dialogs.PasswordPrompts.Count);
    }

    [Fact]
    public async Task Giving_up_on_the_password_reports_what_failed()
    {
        await ViewModel.OpenPathAsync(Fixture("encrypted.7z"));
        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(null);
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Contains(Dialogs.LastDetails, d => d.Contains("wrong password", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Encrypted_file_list_asks_before_opening()
    {
        Dialogs.Passwords.Enqueue(null);
        await ViewModel.OpenPathAsync(Fixture("encrypted-names.7z"));
        Assert.False(ViewModel.HasArchive);

        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(Password);
        await ViewModel.OpenPathAsync(Fixture("encrypted-names.7z"));
        Assert.True(ViewModel.HasArchive);
        Assert.Equal([false, false, true], Dialogs.PasswordPrompts);
    }

    [Fact]
    public async Task Cancel_stops_and_leaves_nothing_behind()
    {
        await ViewModel.OpenPathAsync(CreateZip("large.zip", ("large.bin", new byte[256 * 1024 * 1024])));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        Task running = ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.True(ViewModel.IsBusy);
        Assert.False(ViewModel.OpenCommand.CanExecute(null));
        ViewModel.CancelCommand.Execute(null);
        await running;

        Assert.Equal("Cancelled", ViewModel.Status);
        Assert.False(ViewModel.IsBusy);
        Assert.Empty(OutputFiles());
    }

    [Fact]
    public async Task Closing_while_busy_cleans_up()
    {
        await ViewModel.OpenPathAsync(CreateZip("large.zip", ("large.bin", new byte[256 * 1024 * 1024])));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        Task running = ViewModel.ExtractCommand.ExecuteAsync(null);
        ViewModel.Dispose();
        await running;
        Assert.Empty(OutputFiles());
        Assert.Empty(Dialogs.Messages);
    }

    [Fact]
    public async Task Unsafe_items_are_explained()
    {
        await ViewModel.OpenPathAsync(CreateZip("evil.zip", ("../evil.txt", Encoding.UTF8.GetBytes("x"))));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Contains("unsafe path", Assert.Single(Dialogs.LastDetails));
        Assert.False(File.Exists(Path.Combine(Root, "evil.txt")));
    }
}