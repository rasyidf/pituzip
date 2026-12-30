using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using SevenZip.App.Models;
using SevenZip.App.Views;

namespace SevenZip.App.Tests;

/// <summary>The properties window for archives, items in them, and files on disk.</summary>
public sealed class PropertiesTests : AppTestBase
{
    private string? this[string label] => Dialogs.Properties!.Groups.SelectMany(g => g.Rows).SingleOrDefault(r => r.Label == label)?.Value;

    private async Task ShowAsync(params string[] names)
    {
        await Start.NavigateAsync(Home);
        Start.SelectedItems = [.. Start.Items.Where(i => names.Contains(i.Name))];
        await ViewModel.ShowPropertiesCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task An_archive_on_disk_says_what_is_in_it_without_opening_it()
    {
        ViewModel.ShowExplorerCommand.Execute(null);
        File.Move(CreateZip("a.zip", ("dir/big.txt", new byte[3000]), ("b.txt", [1])), Path.Combine(Home, "a.zip"));
        await ShowAsync("a.zip");
        Assert.Equal(("a.zip", "zip archive"), (Dialogs.Properties!.Name, Dialogs.Properties.Kind));
        Assert.Equal(("2 files, 1 folder", Home, "None"), (this["Contains"], this["Location"], this["Encryption"]));
        Assert.StartsWith("dir/big.txt (", this["Largest file"]);
        Assert.False(ViewModel.HasArchive);

        // One that cannot be read still is a file.
        File.WriteAllText(Path.Combine(Home, "bad.zip"), "nothing");
        await ShowAsync("bad.zip");
        Assert.Equal("7 B", this["Size"]);
        Assert.Empty(Dialogs.Messages);
    }

    [Fact]
    public async Task The_open_archive_and_its_items_have_properties()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", [65, 66])));
        await ViewModel.ShowPropertiesCommand.ExecuteAsync(null);
        Assert.Equal(["Archive", "Content", "Compression", "Protection"], Dialogs.Properties!.Groups.Select(g => g.Title));
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        await ViewModel.ShowPropertiesCommand.ExecuteAsync(null);
        Assert.Equal(("a.txt", "2 B"), (this["Path"], this["Size"]));
        Assert.Contains("Path: a.txt", Dialogs.Properties!.Text);
    }

    [Fact]
    public async Task Folders_count_what_is_below_them()
    {
        ViewModel.ShowExplorerCommand.Execute(null);
        Directory.CreateDirectory(Path.Combine(Home, "folder", "deep"));
        File.WriteAllText(Path.Combine(Home, "folder", "deep", "x"), "123");
        File.WriteAllText(Path.Combine(Home, "y.txt"), "1");
        await ShowAsync("folder");
        Assert.Equal(("1 file", "3 B", "No"), (this["Contains"], this["Size"], this["Hidden"]));
        await ShowAsync("folder", "y.txt");
        Assert.Equal(("2 items", "2 files", "4 B"), (Dialogs.Properties!.Name, this["Contains"], this["Size"]));
        await ShowAsync();
        Assert.Equal(Path.GetFileName(Home), Dialogs.Properties!.Name);
    }

    [AvaloniaFact]
    public void The_window_shows_all_groups()
    {
        var dialog = new PropertiesDialog(new ItemProperties("a", "File", FileKinds.Of("a"), [new("General", [new("Size", "1 B")])]) { Comment = "hello" });
        dialog.Show();
        Assert.Equal(("a", "hello", 1), (dialog.FindControl<SelectableTextBlock>("NameText")!.Text, dialog.FindControl<SelectableTextBlock>("CommentText")!.Text,
            dialog.FindControl<ItemsControl>("GroupList")!.ItemCount));
        dialog.Close();
    }
}