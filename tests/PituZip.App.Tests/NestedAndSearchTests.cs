using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;

namespace PituZip.App.Tests;

public sealed class NestedAndSearchTests : AppTestBase
{
    private static byte[] Text(string value) => Encoding.UTF8.GetBytes(value);

    private string CreateTarGz(string name)
    {
        string path = Path.Combine(Root, name);
        using var gzip = new GZipStream(File.Create(path), CompressionLevel.Fastest);
        using var tar = new TarWriter(gzip);
        tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "src/main.c") { DataStream = new MemoryStream(Text("int main;")) });
        return path;
    }

    /// <summary>outer.zip with box/inner.zip, which has deep/a.txt.</summary>
    private async Task OpenInnerAsync()
    {
        string inner = CreateZip("inner.zip", ("deep/a.txt", Text("inside")));
        string outer = CreateZip("outer.zip", ("box/inner.zip", File.ReadAllBytes(inner)), ("top.txt", Text("top")));
        await ViewModel.OpenPathAsync(outer);
        ViewModel.NavigateCommand.Execute(ViewModel.Items[0]);
        await ViewModel.OpenItemCommand.ExecuteAsync(ViewModel.Items[0]);
    }

    [Fact]
    public async Task Goes_straight_into_a_compressed_tar()
    {
        string path = CreateTarGz("code.tar.gz");
        await ViewModel.OpenPathAsync(path);

        Assert.Equal("src", Assert.Single(ViewModel.Items).Name);
        Assert.Equal(["code.tar.gz", "code.tar"], ViewModel.Breadcrumbs.Select(b => b.Name));
        Assert.Equal([path], Start.Recent.Select(r => r.Path));

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Root, "code"), Dialogs.SuggestedDestination);
        Assert.Equal(["src/main.c"], OutputFiles());
        Assert.Empty(Dialogs.Messages);
    }

    [Fact]
    public async Task Opens_an_archive_inside_an_archive_and_goes_back()
    {
        await OpenInnerAsync();
        Assert.Equal(["outer.zip", "box", "inner.zip"], ViewModel.Breadcrumbs.Select(b => b.Name));
        Assert.Equal("deep", Assert.Single(ViewModel.Items).Name);
        Assert.True(ViewModel.IsNested);
        Assert.False(ViewModel.CanEdit);
        Assert.Contains(ViewModel.Details.Rows, r => r.Label == "Inside" && r.Value.EndsWith("outer.zip", StringComparison.Ordinal));

        await ViewModel.RevealCommand.ExecuteAsync(null);
        Assert.Equal([Path.Combine(Root, "outer.zip")], Dialogs.Revealed);

        ViewModel.UpCommand.Execute(null);
        Assert.Equal("box", ViewModel.CurrentFolder!.Name);
        Assert.False(ViewModel.IsNested);
        Assert.True(ViewModel.CanEdit);
        Assert.StartsWith("outer.zip", ViewModel.Title);
        ViewModel.UpCommand.Execute(null);
        Assert.False(ViewModel.UpCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_path_leads_from_an_inner_archive_to_any_outer_folder()
    {
        await OpenInnerAsync();
        ViewModel.NavigateCommand.Execute(ViewModel.Items[0]);
        ViewModel.NavigateCommand.Execute(ViewModel.Breadcrumbs[0].Node);
        Assert.False(ViewModel.IsNested);
        Assert.Equal(["box", "top.txt"], ViewModel.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Opening_another_archive_leaves_all_inner_ones()
    {
        await OpenInnerAsync();
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        Assert.False(ViewModel.IsNested);
        Assert.Equal("plain.7z", Assert.Single(ViewModel.Breadcrumbs).Name);
        File.Delete(Path.Combine(Root, "outer.zip"));

        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.False(ViewModel.HasArchive);
    }

    [Fact]
    public async Task Opens_a_file_with_its_app_and_removes_the_copy_at_the_end()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("docs/note.txt", Text("hello"))));
        ViewModel.SelectedItems = [ViewModel.Items[0].Children[0]];
        await ViewModel.OpenInDefaultAppCommand.ExecuteAsync(null);

        string opened = Assert.Single(Dialogs.OpenedFiles);
        Assert.Equal("note.txt", Path.GetFileName(opened));
        Assert.Equal("hello", File.ReadAllText(opened));
        Assert.Empty(Dialogs.Confirmations);
        ViewModel.Dispose();
        Assert.False(File.Exists(opened));
    }

    [Fact]
    public async Task Asks_before_opening_a_program()
    {
        Dialogs.Confirm = false;
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("setup.EXE", Text("MZ"))));
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        await ViewModel.OpenInDefaultAppCommand.ExecuteAsync(null);
        Assert.Single(Dialogs.Confirmations);
        Assert.Empty(Dialogs.OpenedFiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_link_is_treated_like_a_program_as_its_name_says_nothing(bool agree)
    {
        string path = Path.Combine(Root, "links.tar");
        using (var writer = new System.Formats.Tar.TarWriter(File.Create(path)))
        {
            writer.WriteEntry(new System.Formats.Tar.PaxTarEntry(System.Formats.Tar.TarEntryType.RegularFile, "run.command") { DataStream = new MemoryStream(Text("x")) });
            writer.WriteEntry(new System.Formats.Tar.PaxTarEntry(System.Formats.Tar.TarEntryType.SymbolicLink, "letter.txt")
            {
                LinkName = "run.command",
                Mode = UnixFileMode.UserRead,
            });
        }

        Dialogs.Confirm = agree;
        await ViewModel.OpenPathAsync(path);
        ViewModel.SelectedItems = [ViewModel.Items.Single(i => i.Name == "letter.txt")];
        await ViewModel.OpenInDefaultAppCommand.ExecuteAsync(null);
        Assert.Single(Dialogs.Confirmations);
        Assert.Equal(agree ? ["letter.txt"] : [], Dialogs.OpenedFiles.Select(Path.GetFileName));
    }

    [Fact]
    public async Task An_unsafe_path_is_not_opened()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("../evil.txt", Text("x"))));
        ArchiveNode evil = ViewModel.Breadcrumbs[0].Node.SelfAndDescendants().Single(n => n.Name == "evil.txt");
        await ViewModel.OpenItemCommand.ExecuteAsync(evil);
        Assert.Empty(Dialogs.OpenedFiles);
        Assert.Contains("unsafe path", Assert.Single(Dialogs.LastDetails));
    }

    [Theory]
    [InlineData("NOTE", new[] { "notes", "note.txt" })]
    [InlineData("*.txt", new[] { "b.txt", "note.txt" })]
    [InlineData("nothing", new string[0])]
    public async Task Finds_items_in_all_folders(string text, string[] expected)
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("notes/note.txt", Text("1")), ("notes/x/b.txt", Text("2")), ("c.md", Text("3"))));
        ViewModel.SearchText = text;
        Assert.Equal(expected, ViewModel.Items.Select(i => i.Name));
        Assert.Equal(expected.Length == 0, ViewModel.IsFolderEmpty);
        ViewModel.SearchText = " ";
        Assert.Equal(["notes", "c.md"], ViewModel.Items.Select(i => i.Name));
    }

    [AvaloniaFact]
    public async Task Search_box_shows_the_folder_column_and_escape_clears_it()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        window.FocusSearch();
        window.KeyTextInput("hello");
        Dispatcher.UIThread.RunJobs();
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        Assert.Equal("hello.txt", Assert.Single(ViewModel.Items).Name);
        Assert.True(grid.Columns[^1].IsVisible);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(ViewModel.IsSearching);
        Assert.False(grid.Columns[^1].IsVisible);
        window.Close();
    }

    [Fact]
    public async Task Shows_the_checksum_of_the_archive()
    {
        string path = CreateZip("a.zip", ("a.txt", Text("a")));
        string expected = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        await ViewModel.ChecksumCommand.ExecuteAsync(null);
        Assert.Contains("Select one file", Assert.Single(Dialogs.Messages));

        await ViewModel.OpenPathAsync(path);
        await ViewModel.ChecksumCommand.ExecuteAsync(null);
        Assert.Equal(("a.zip", expected), (Dialogs.Checksums!.FileName, Assert.Single(Dialogs.Checksums.Values).Value));
        Assert.Equal(expected, Dialogs.Checksums.Text);
    }

    [Fact]
    public async Task Looks_in_files_of_the_folder_and_below_when_asked()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("one.txt", "a Needle"u8.ToArray()), ("docs/two.txt", "needle"u8.ToArray()),
            ("docs/needle.txt", "nothing"u8.ToArray()), ("docs/x.bin", [0, 1, 2, 0])));
        ViewModel.SearchesInFiles = true;
        ViewModel.SearchText = "needle";
        Assert.False(ViewModel.IsSearching);
        await ViewModel.SearchInFilesCommand.ExecuteAsync(null);
        Assert.Equal(["one.txt", "two.txt"], ViewModel.Items.Select(i => i.Name).Order());
        Assert.Equal("2 items found in a.zip. 1 file left out, as they are not text", ViewModel.Status);

        ViewModel.MatchesCase = true;
        await ViewModel.SearchInFilesCommand.ExecuteAsync(null);
        Assert.Equal(["two.txt"], ViewModel.Items.Select(i => i.Name));

        ViewModel.SearchesInFiles = false;
        Assert.Equal(["needle.txt"], ViewModel.Items.Select(i => i.Name));
        ViewModel.SearchText = string.Empty;
        Assert.False(ViewModel.IsSearching);

        ViewModel.SearchesInFiles = true;
        ViewModel.NavigateCommand.Execute(ViewModel.Items.Single(i => i.Name == "docs"));
        ViewModel.SearchText = "needle";
        await ViewModel.SearchInFilesCommand.ExecuteAsync(null);
        Assert.Equal(["two.txt"], ViewModel.Items.Select(i => i.Name));
        Assert.Empty(Dialogs.Messages);
    }
}