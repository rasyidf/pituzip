using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;

namespace PituZip.App.Tests;

/// <summary>The context menus of the explorer, and the commands that only they have.</summary>
public sealed class ContextMenuTests : AppTestBase
{
    private static readonly string FileManager = MainMenu.FileManagerLabel;

    private string AddHome(string name, string fixture = "plain.7z")
    {
        string path = Path.Combine(Home, name);
        File.Copy(Fixture(fixture), path);
        return path;
    }

    private async Task SelectAsync(params string[] names)
    {
        await Start.NavigateAsync(Home);
        Start.SelectedItems = [.. Start.Items.Where(i => names.Contains(i.Name))];
        Assert.Equal(names.Length, Start.SelectedItems.Count);
    }

    private MainWindow ShowWindow()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        ViewModel.ShowExplorerCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window;
    }

    /// <summary>Right-clicks and returns the items of the menu, without separators.</summary>
    private static string[] RightClick(Window window, FlyoutBase flyout, Point point)
    {
        var menu = (MenuFlyout)flyout;
        menu.Hide();
        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        if (!menu.IsOpen)
        {
            return [];
        }

        // Two separators in a row, or one at an end, would look broken.
        Control[] visible = [.. menu.Items.OfType<Control>().Where(c => c.IsVisible)];
        Assert.IsNotType<Separator>(visible[0]);
        Assert.IsNotType<Separator>(visible[^1]);
        Assert.DoesNotContain(visible.Zip(visible.Skip(1)), p => p is { First: Separator, Second: Separator });
        return [.. visible.OfType<MenuItem>().Select(i => (string)i.Header!)];
    }

    private static Point RowOf(Window window, DataGrid grid, Func<object, bool> isItem)
    {
        DataGridRow row = grid.GetVisualDescendants().OfType<DataGridRow>().Single(r => r.IsVisible && r.DataContext is { } item && isItem(item));
        return row.TranslatePoint(new Point(40, row.Bounds.Height / 2), window)!.Value;
    }

    private static Point EmptyPart(Window window, DataGrid grid) =>
        grid.TranslatePoint(new Point(60, grid.Bounds.Height - 30), window)!.Value;

    [AvaloniaFact]
    public async Task Disk_menu_fits_what_is_clicked()
    {
        Directory.CreateDirectory(Path.Combine(Home, "folder"));
        AddHome("photos.7z");
        File.WriteAllText(Path.Combine(Home, "notes.txt"), "x");
        await Start.NavigateAsync(Home);
        MainWindow window = ShowWindow();
        DiskList list = window.FindControl<DiskList>("DiskView")!;
        FlyoutBase menu = list.Grid.ContextFlyout!;
        string[] Click(string name) => RightClick(window, menu, RowOf(window, list.Grid, i => ((DiskItem)i).Name == name));

        Assert.Equal(["Open", "Preview", "Extract…", "Extract here", "Extract to “photos”", "Test", "Convert…", "Compress…", "Compress to “photos (2).7z”", "Checksums…", "Create SHA-256 file",
            "Copy", "Analyze…", FileManager, "Copy path", "Properties…"], Click("photos.7z"));
        Assert.Equal("photos.7z", Assert.Single(Start.SelectedItems).Name);
        Assert.Equal(["Open", "Compress…", "Compress to “folder.7z”", "Copy", "Analyze…", FileManager, "Copy path", "Properties…"], Click("folder"));
        Assert.Equal(["Preview", "Open in default app", "Open as archive", "Compress…", "Compress to “notes.7z”", "Checksums…", "Create SHA-256 file",
            "Copy", "Analyze…", FileManager, "Copy path", "Properties…"], Click("notes.txt"));

        // Clicking one of several selected items keeps them all.
        list.Grid.SelectAll();
        Assert.Equal(["Compress (3)…", $"Compress to “{Path.GetFileName(Home)}.7z”", "Copy", "Analyze…", FileManager, "Copy path", "Properties…"], Click("folder"));
        Assert.Equal(3, Start.SelectedItems.Count);

        Assert.Equal(["Compress this folder…", "Paste", "Analyze…", FileManager, "Copy path", "Properties…", "Show hidden files"],
            RightClick(window, menu, EmptyPart(window, list.Grid)));
        Assert.Empty(Start.SelectedItems);

        DataGridColumnHeader header = list.Grid.GetVisualDescendants().OfType<DataGridColumnHeader>().First(h => h.Content as string == "Size");
        Assert.Empty(RightClick(window, menu, header.TranslatePoint(new Point(10, 10), window)!.Value));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Empty_folder_has_a_menu_too()
    {
        MainWindow window = ShowWindow();
        await Start.NavigateAsync(Directory.CreateDirectory(Path.Combine(Home, "empty")).FullName);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        DataGrid grid = window.FindControl<DiskList>("DiskView")!.Grid;
        Point middle = grid.TranslatePoint(new Point(grid.Bounds.Width / 2, grid.Bounds.Height / 2), window)!.Value;
        Assert.Contains("Compress this folder…", RightClick(window, grid.ContextFlyout!, middle));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Archive_menu_fits_what_is_clicked()
    {
        await ViewModel.OpenPathAsync(AddHome("photos.7z"));
        MainWindow window = ShowWindow();
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        Assert.Equal(["Open", "Extract…", "Test", "Rename…", "Delete…", "Copy", "Analyze…", "Copy path", "Properties…"],
            RightClick(window, grid.ContextFlyout!, RowOf(window, grid, _ => true)));
        Assert.Single(ViewModel.SelectedItems);
        Assert.Equal(["Extract all…", "Test all", "Add files…", "Add folders…", "Convert…", "Comment…", "Paste", "Analyze…", FileManager, "Copy path", "Properties…", "Close archive"],
            RightClick(window, grid.ContextFlyout!, EmptyPart(window, grid)));
        Assert.Empty(ViewModel.SelectedItems);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Files_in_an_archive_are_previewed_or_opened_in_another_app()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", [65]), ("b.zip", [66])));
        MainWindow window = ShowWindow();
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        string[] Click(string name) => RightClick(window, grid.ContextFlyout!, RowOf(window, grid, i => ((ArchiveNode)i).Name == name));
        Assert.Equal(["Preview", "Open in default app", "Extract…"], Click("a.txt").Take(3));
        Assert.Equal(["Open", "Preview", "Open in default app"], Click("b.zip").Take(3));
        window.Close();
    }

    [Fact]
    public async Task Extracts_here_and_asks_before_replacing()
    {
        File.Move(CreateZip("a.zip", ("x.txt", [1]), ("y.txt", [2])), Path.Combine(Home, "a.zip"));
        File.WriteAllText(Path.Combine(Home, "x.txt"), "mine");
        await SelectAsync("a.zip");
        Dialogs.OverwriteAnswers.Enqueue(new OverwriteAnswer(OverwriteMode.Skip, ForAll: false));
        await ViewModel.ExtractBesideCommand.ExecuteAsync(null);

        Assert.Empty(Dialogs.OverwriteAnswers);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Home, "x.txt")));
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(Home, "y.txt")));
        Assert.False(ViewModel.HasArchive);
        Assert.Contains(Start.Items, i => i.Name == "y.txt");
    }

    [Fact]
    public async Task Extracts_to_a_folder_with_the_name_of_the_archive_and_shows_it()
    {
        File.Move(CreateZip("my_trip.zip", ("x.txt", [1])), Path.Combine(Home, "my_trip.zip"));
        await SelectAsync("my_trip.zip");
        Assert.Equal("Extract to “my__trip”", ViewModel.ExtractToFolderLabel);
        await ViewModel.ExtractToFolderCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(Home, "my_trip", "x.txt")));
        Assert.Equal("Extracted 1 archive to my_trip", ViewModel.Status);
        Assert.Equal("my_trip", Start.ItemToShow!.Name);
    }

    [Fact]
    public async Task Extracts_several_archives_to_separate_folders()
    {
        File.Move(CreateZip("a.zip", ("x.txt", [1])), Path.Combine(Home, "a.zip"));
        AddHome("a.7z");
        await SelectAsync("a.zip", "a.7z");
        Assert.Equal("Extract to separate folders", ViewModel.ExtractToFolderLabel);
        await ViewModel.ExtractToFolderCommand.ExecuteAsync(null);
        Assert.True(Directory.Exists(Path.Combine(Home, "a")));
        Assert.True(Directory.Exists(Path.Combine(Home, "a (2)")));
    }

    [Theory]
    [InlineData("a.tar.gz", "a", true)]
    [InlineData("a.7z.001", "a", true)]
    [InlineData("a.7z.002", "a.7z", true)]
    [InlineData("a.7z.age", "a", true)]
    [InlineData("notes.002", "notes", false)]
    public async Task Knows_archives_and_their_folder_names(string name, string folder, bool isArchive)
    {
        File.WriteAllText(Path.Combine(Home, name), "x");
        await SelectAsync(name);
        Assert.Equal(isArchive, Start.HasOnlyArchivesSelected);
        Assert.Equal($"Extract to “{folder}”", ViewModel.ExtractToFolderLabel);
    }

    [Fact]
    public async Task Opens_a_file_with_its_usual_app_and_compresses_the_folder()
    {
        string file = Path.Combine(Home, "notes.txt");
        File.WriteAllText(file, "x");
        await SelectAsync("notes.txt");
        await ViewModel.OpenInDefaultAppCommand.ExecuteAsync(null);
        Assert.Equal([file], Dialogs.OpenedFiles);
        await ViewModel.CompressFolderCommand.ExecuteAsync(null);
        Assert.Equal(Home, Dialogs.SuggestedArchive);
    }

    [AvaloniaFact]
    public async Task Presets_have_a_submenu_that_follows_them()
    {
        File.WriteAllText(Path.Combine(Home, "notes.txt"), "x");
        await Start.NavigateAsync(Home);
        MainWindow window = ShowWindow();
        DiskList list = window.FindControl<DiskList>("DiskView")!;
        string[] Click() => RightClick(window, list.Grid.ContextFlyout!, RowOf(window, list.Grid, _ => true));
        MenuItem menu = list.FindControl<MenuItem>("PresetMenu")!;
        Assert.DoesNotContain("Compress with preset", Click());

        Settings.Presets = [new("My_backup", "7z")];
        Assert.Contains("Compress with preset", Click());
        Settings.Presets = [new("Small", "zip"), new("Web", "zip")];
        Click();
        menu.IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        // What is on the screen, not only what was set.
        MenuItem[] shown = [.. window.GetVisualDescendants().OfType<MenuItem>().Where(i => i.CommandParameter is CompressPreset)];
        Assert.Equal(["Small", "Web"], shown.Select(i => i.Header));
        await ViewModel.CompressWithPresetCommand.ExecuteAsync((CompressPreset)shown[1].CommandParameter!);
        Assert.Equal("Web", Dialogs.UsedPreset!.Name);
        window.Close();
    }

    [Fact]
    public async Task Compresses_without_questions_and_selects_the_archive()
    {
        File.WriteAllText(Path.Combine(Home, "my_notes.txt"), "x");
        Settings.Format = "zip";
        await SelectAsync("my_notes.txt");
        Assert.Equal("Compress to “my__notes.zip”", ViewModel.CompressQuicklyLabel);
        await ViewModel.CompressQuicklyCommand.ExecuteAsync(null);
        Assert.Null(Dialogs.SuggestedArchive);
        Assert.Equal(("Compressed 1 item into my_notes.zip", "my_notes.zip", false), (ViewModel.Status, Start.ItemToShow!.Name, ViewModel.HasArchive));

        // It never replaces one.
        await SelectAsync("my_notes.txt");
        await ViewModel.CompressQuicklyCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(Home, "my_notes (2).zip")));

        // A format for one file does not fit a selection of several.
        Settings.Format = "gz";
        await SelectAsync("my_notes.txt", "my_notes.zip");
        Assert.EndsWith(".7z”", ViewModel.CompressQuicklyLabel);
    }
}