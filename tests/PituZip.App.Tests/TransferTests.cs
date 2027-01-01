using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;

namespace PituZip.App.Tests;

/// <summary>Copying, pasting and dragging files out of the lists.</summary>
public sealed class TransferTests : AppTestBase
{
    private Task OpenZipAsync() => ViewModel.OpenPathAsync(CreateZip("a.zip", ("dir/sub/a.txt", [1]), ("b.txt", [2]), ("c.txt", [3])));

    [Fact]
    public async Task Copies_items_of_an_archive_as_files()
    {
        await OpenZipAsync();
        Assert.False(ViewModel.CopyCommand.CanExecute(null));
        ViewModel.SelectedItems = [.. ViewModel.Items.Where(i => i.Name != "c.txt")];
        await ViewModel.CopyCommand.ExecuteAsync(null);
        string[] first = [.. Dialogs.CopiedFiles];
        Assert.Equal(["dir", "b.txt"], first.Select(Path.GetFileName));
        Assert.Equal([1], File.ReadAllBytes(Path.Combine(first[0], "sub", "a.txt")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(first[0])!, "c.txt")));
        Assert.Equal("Copied 2 items", ViewModel.Status);

        // The same again is not unpacked twice, but something else is.
        await ViewModel.CopyCommand.ExecuteAsync(null);
        Assert.Equal(first, Dialogs.CopiedFiles);
        ViewModel.SelectedItems = [ViewModel.Items[2]];
        await ViewModel.CopyCommand.ExecuteAsync(null);
        Assert.Equal([3], File.ReadAllBytes(Assert.Single(Dialogs.CopiedFiles)));

        // Another app may still paste after the archive is closed, until this one closes.
        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.True(File.Exists(first[1]));
        ViewModel.Dispose();
        Assert.False(File.Exists(first[1]));
    }

    [Fact]
    public async Task Items_with_unsafe_paths_are_not_copied()
    {
        File.WriteAllText(Path.Combine(Root, "evil.txt"), "outside");
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("../evil.txt", [1])));
        ViewModel.SelectedItems = [.. ViewModel.Items];
        Assert.Empty(await ViewModel.GetSelectedFilesAsync());
    }

    [Fact]
    public async Task Pastes_into_an_archive_and_a_folder()
    {
        string source = Directory.CreateDirectory(Path.Combine(Root, "new", "inner")).Parent!.FullName;
        File.WriteAllText(Path.Combine(source, "inner", "x.txt"), "x");
        string single = Path.Combine(Root, "b.txt");
        File.WriteAllText(single, "other");

        await OpenZipAsync();
        Dialogs.CopiedFiles = [source];
        await ViewModel.PasteCommand.ExecuteAsync(null);
        Assert.Contains("new", ViewModel.Items.Select(i => i.Name));
        await ViewModel.CloseCommand.ExecuteAsync(null);

        await Start.NavigateAsync(Home);
        Dialogs.CopiedFiles = [source, single];
        await ViewModel.PasteCommand.ExecuteAsync(null);
        await ViewModel.PasteCommand.ExecuteAsync(null);
        Assert.Equal(["b (2).txt", "b.txt", "new", "new (2)"], Start.Items.Select(i => i.Name).Order(StringComparer.Ordinal));
        Assert.Equal("x", File.ReadAllText(Path.Combine(Home, "new (2)", "inner", "x.txt")));
        Assert.Equal("Pasted 2 items", ViewModel.Status);

        Dialogs.CopiedFiles = [];
        await ViewModel.PasteCommand.ExecuteAsync(null);
        Assert.Contains("no files", ViewModel.Status);
    }

    [Fact]
    public void A_folder_is_not_copied_into_itself()
    {
        string inner = Directory.CreateDirectory(Path.Combine(Home, "a", "b")).FullName;
        Assert.Throws<IOException>(() => FileCopy.Copy(Path.Combine(Home, "a"), inner, [], CancellationToken.None));
        Assert.Empty(Directory.GetFileSystemEntries(inner));
    }

    [Fact]
    public void Links_are_copied_as_links()
    {
        string source = Directory.CreateDirectory(Path.Combine(Home, "a", "sub")).Parent!.FullName, target = Directory.CreateDirectory(Path.Combine(Home, "to")).FullName;
        File.WriteAllText(Path.Combine(source, "file.txt"), "x");
        File.CreateSymbolicLink(Path.Combine(source, "link"), "file.txt");
        Directory.CreateSymbolicLink(Path.Combine(source, "sub", "loop"), "..");
        var problems = new List<string>();
        string copy = FileCopy.Copy(source, target, problems, CancellationToken.None);
        Assert.Empty(problems);
        Assert.Equal("file.txt", new FileInfo(Path.Combine(copy, "link")).LinkTarget);
        Assert.Equal("..", new DirectoryInfo(Path.Combine(copy, "sub", "loop")).LinkTarget);
        Assert.Equal("file.txt", new FileInfo(FileCopy.Copy(Path.Combine(source, "link"), target, problems, CancellationToken.None)).LinkTarget);
    }

    [AvaloniaFact]
    public async Task Dragging_takes_the_whole_selection()
    {
        await OpenZipAsync();
        var window = new MainWindow { DataContext = ViewModel, Width = 1000, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        Point Row(int index)
        {
            DataGridRow row = grid.GetVisualDescendants().OfType<DataGridRow>().First(r => r.DataContext == ViewModel.Items[index]);
            return row.TranslatePoint(new Point(60, 10), window)!.Value;
        }

        var dropped = new List<string[]>();
        Func<PointerPressedEventArgs, DataTransfer, Task> original = DragOut.Start;
        DragOut.Start = (_, data) =>
        {
            Assert.True(DragOut.IsActive);
            dropped.Add([.. data.TryGetFiles()!.Select(f => f.TryGetLocalPath()!)]);
            return Task.CompletedTask;
        };
        try
        {
            grid.SelectedItems.Clear();
            grid.SelectedItems.Add(ViewModel.Items[1]);
            grid.SelectedItems.Add(ViewModel.Items[2]);
            Point start = Row(1);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Point(2, 0), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(dropped);
            for (int i = 0; i < 500 && dropped.Count == 0; i++)
            {
                window.MouseMove(start + new Point(20 + i % 2, 0), RawInputModifiers.LeftMouseButton);
                await Task.Delay(10);
            }

            window.MouseUp(start, MouseButton.Left);
            Assert.Equal(["b.txt", "c.txt"], Assert.Single(dropped).Select(p => Path.GetFileName(p)));
            Assert.Equal(2, grid.SelectedItems.Count);
            Assert.False(DragOut.IsActive);

            // A click without moving selects one row, as in other lists.
            window.MouseDown(start, MouseButton.Left);
            window.MouseUp(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([ViewModel.Items[1]], grid.SelectedItems.OfType<ArchiveNode>());
            Assert.Single(dropped);
        }
        finally
        {
            DragOut.Start = original;
            window.Close();
        }
    }
}