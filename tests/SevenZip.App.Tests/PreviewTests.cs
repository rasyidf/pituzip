using System.IO.Compression;
using System.Text;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.App.Views;
using SevenZip.Engine;

namespace SevenZip.App.Tests;

/// <summary>Looking into files, in an archive and on disk.</summary>
public sealed class PreviewTests : AppTestBase
{
    // One red pixel.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==");

    private static readonly Lazy<SevenZipLibrary> Engine = new(() => SevenZipLibrary.Load());

    private FilePreview Load(string name, byte[] content)
    {
        string path = Path.Combine(Root, name);
        File.WriteAllBytes(path, content);
        return FilePreview.Load(path, Engine);
    }

    [Fact]
    public void Texts_are_read_in_common_encodings()
    {
        FilePreview preview = Load("a.md", Encoding.UTF8.GetBytes("één\r\n文\n"));
        Assert.Equal(PreviewKind.Text, preview.Kind);
        Assert.Equal(["één", "文", ""], preview.Lines);

        Assert.Equal(["één"], Load("b.txt", [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("één")]).Lines);
        Assert.Equal(["één"], Load("c.txt", Encoding.Latin1.GetBytes("één")).Lines);

        // The start of a long text can end within a character.
        Assert.Equal("a", FilePreview.Decode([(byte)'a', 0xE6, 0x96], isCut: true));
        Assert.Equal(3, Load("long.txt", Encoding.UTF8.GetBytes(new string('x', 4001))).Lines.Count);
    }

    [Fact]
    public void Other_files_are_shown_as_bytes()
    {
        FilePreview preview = Load("a.bin", [0, 1, .. "Hello, archive world"u8]);
        Assert.Equal(PreviewKind.Bytes, preview.Kind);
        Assert.Equal(2, preview.Lines.Count);
        Assert.StartsWith("00000000  00 01 48 65", preview.Lines[0]);
        Assert.EndsWith("..Hello, archive", preview.Lines[0]);

        Assert.Equal(PreviewKind.Message, Load("empty.txt", []).Kind);
        Assert.Equal(PreviewKind.Text, Load("not-really.png", "text"u8.ToArray()).Kind);
        Assert.Equal(PreviewKind.Text, Load("not-really.zip", "text"u8.ToArray()).Kind);
    }

    [AvaloniaFact]
    public void Pictures_and_archives_have_their_own_view()
    {
        FilePreview preview = Load("a.png", Png);
        Assert.Equal(PreviewKind.Image, preview.Kind);
        Assert.StartsWith("1 × 1 pixels", preview.Info);
        var dialog = new PreviewDialog(preview);
        dialog.Show();
        dialog.Close();

        preview = FilePreview.Load(Fixture("plain.7z"), Engine);
        Assert.Equal(PreviewKind.Archive, preview.Kind);
        Assert.Contains("docs/hello.txt", preview.Files.Select(f => f.FullPath));
        Assert.Equal(PreviewKind.Message, FilePreview.Load(Fixture("encrypted-names.7z"), Engine).Kind);
    }

    [Fact]
    public async Task Previews_an_item_of_an_archive_and_leaves_nothing_behind()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("dir/notes.txt", "one\ntwo"u8.ToArray()), ("inner.zip", ZipBytes("deep.txt"))));
        Assert.False(ViewModel.PreviewCommand.CanExecute(null));
        ViewModel.SelectedItems = [ViewModel.Items.First(i => i.IsDirectory)];
        Assert.False(ViewModel.PreviewCommand.CanExecute(null));

        ViewModel.SelectedItems = [ViewModel.Items.First(i => i.Name == "inner.zip")];
        string status = ViewModel.Status;
        await ViewModel.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(["deep.txt"], Dialogs.Preview!.Files.Select(f => f.FullPath));
        Assert.Equal(status, ViewModel.Status);
        Assert.False(ViewModel.IsNested);

        ViewModel.NavigateCommand.Execute(ViewModel.Items.First(i => i.IsDirectory));
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        await ViewModel.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(["one", "two"], Dialogs.Preview!.Lines);
        Assert.Empty(Dialogs.OpenedFiles);
    }

    [Fact]
    public async Task Opening_a_file_that_is_no_archive_previews_it()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", "packed"u8.ToArray())));
        await ViewModel.OpenItemCommand.ExecuteAsync(ViewModel.Items[0]);
        Assert.Equal(["packed"], Dialogs.Preview!.Lines);
        Assert.Empty(Dialogs.OpenedFiles);

        // The copy for the other app stays, unlike the one for the preview.
        Dialogs.OpenFromPreview = true;
        await ViewModel.OpenItemCommand.ExecuteAsync(ViewModel.Items[0]);
        Assert.Equal("packed", File.ReadAllText(Assert.Single(Dialogs.OpenedFiles)));
        await ViewModel.CloseCommand.ExecuteAsync(null);

        string path = Path.Combine(Home, "b.txt");
        File.WriteAllText(path, "on disk");
        File.Copy(Fixture("plain.7z"), Path.Combine(Home, "renamed.dat"));
        await Start.NavigateAsync(Home);
        Dialogs.OpenedFiles.Clear();
        await ViewModel.OpenDiskItemCommand.ExecuteAsync(Start.Items.Single(i => i.Name == "b.txt"));
        Assert.Equal(["on disk"], Dialogs.Preview.Lines);
        Assert.Equal([path], Dialogs.OpenedFiles);
        Assert.False(ViewModel.HasArchive);

        // An archive with an unusual name can still be opened.
        Start.SelectedItems = [Start.Items.Single(i => i.Name == "renamed.dat")];
        await ViewModel.OpenAsArchiveCommand.ExecuteAsync(null);
        Assert.True(ViewModel.HasArchive);
    }

    [AvaloniaFact]
    public async Task Space_and_Enter_preview_in_both_lists()
    {
        File.WriteAllText(Path.Combine(Home, "b.txt"), "on disk");
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        ViewModel.ShowExplorerCommand.Execute(null);
        await Start.NavigateAsync(Home);
        await PressAsync(window.FindControl<DiskList>("DiskView")!.Grid, Start.Items[0], "on disk");
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", "packed"u8.ToArray())));
        await PressAsync(window.FindControl<DataGrid>("ItemsGrid")!, ViewModel.Items[0], "packed");
        window.Close();

        async Task PressAsync(DataGrid grid, object item, string text)
        {
            foreach (PhysicalKey key in new[] { PhysicalKey.Space, PhysicalKey.Enter })
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                grid.SelectedItem = item;
                grid.Focus();
                FilePreview? before = Dialogs.Preview;
                window.KeyPressQwerty(key, RawInputModifiers.None);
                for (int i = 0; i < 500 && (Dialogs.Preview == before || ViewModel.IsBusy); i++)
                {
                    await Task.Delay(10, TestContext.Current.CancellationToken);
                }

                Assert.NotSame(before, Dialogs.Preview);
                Assert.Equal([text], Dialogs.Preview!.Lines);
            }
        }
    }

    [Fact]
    public async Task The_preview_goes_through_the_files_in_the_shown_order()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("dir/x.txt", "x"u8.ToArray()), ("a.txt", "a"u8.ToArray()), ("b.txt", "b"u8.ToArray()), ("c.txt", "c"u8.ToArray())));
        ViewModel.ShownOrder = () => ViewModel.Items.Reverse().ToList();
        ViewModel.SelectedItems = [ViewModel.Items.Single(i => i.Name == "b.txt")];
        string status = ViewModel.Status;
        var app = new SystemApp("Editor", "/editor");
        Dialogs.UsePreview = async session =>
        {
            Assert.Equal(["c.txt", "b.txt", "a.txt"], session.Names);
            Assert.Equal(1, session.Index);
            Assert.Equal(["a"], (await session.LoadAsync(2))!.Lines);
            Assert.Equal(["c"], (await session.LoadAsync(0))!.Lines);
            return new PreviewAnswer(0, UseDefaultApp: false, app);
        };
        await ViewModel.PreviewCommand.ExecuteAsync(null);
        (string path, SystemApp? used) = Assert.Single(Dialogs.OpenedWith);
        Assert.Equal(("c", app), (File.ReadAllText(path), used));
        Assert.Equal(status, ViewModel.Status);

        File.WriteAllText(Path.Combine(Home, "1.txt"), "1");
        File.WriteAllText(Path.Combine(Home, "2.txt"), "2");
        Directory.CreateDirectory(Path.Combine(Home, "folder"));
        ViewModel.ShownOrder = null;
        await ViewModel.CloseCommand.ExecuteAsync(null);
        await Start.NavigateAsync(Home);
        Dialogs.UsePreview = session =>
        {
            Assert.Equal(["1.txt", "2.txt"], session.Names);
            Assert.Equal(1, session.Index);
            return Task.FromResult<PreviewAnswer?>(null);
        };
        await ViewModel.OpenDiskItemCommand.ExecuteAsync(Start.Items.Single(i => i.Name == "2.txt"));
    }

    [AvaloniaFact]
    public async Task The_window_moves_with_buttons_and_keys_and_only_the_last_wish_counts()
    {
        var waiting = new Dictionary<int, TaskCompletionSource<FilePreview?>>();
        int cancelled = 0;
        var session = new PreviewSession(["0", "1", "2", "3"], 0, Load("0", "0"u8.ToArray()), i => (waiting[i] = new()).Task, () => cancelled++);
        var dialog = new PreviewDialog(session);
        dialog.Show();
        string Position() => dialog.FindControl<TextBlock>("PositionText")!.Text!;
        Button previous = dialog.FindControl<Button>("PreviousButton")!, next = dialog.FindControl<Button>("NextButton")!;
        Assert.Equal(("1 of 4", false, true), (Position(), previous.IsEnabled, next.IsEnabled));

        dialog.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        dialog.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        dialog.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.Equal(("4 of 4", 2, "0"), (Position(), cancelled, dialog.Title));
        waiting[1].SetResult(null);
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        waiting[3].SetResult(Load("3", "3"u8.ToArray()));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("3", "3", false), (dialog.Title, dialog.SelectedText, next.IsEnabled));
        Assert.False(waiting.ContainsKey(2));

        // One that cannot be read does not end it.
        Task move = dialog.MoveAsync(-1);
        waiting[2].SetResult(null);
        await move;
        Assert.Equal(("2", "3 of 4"), (dialog.Title, Position()));
        dialog.Close();
    }

    [AvaloniaFact]
    public void Pictures_can_be_zoomed()
    {
        var dialog = new PreviewDialog(FilePreview.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "wide.png"), Engine));
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        double fit = dialog.Zoom;
        Image picture = dialog.FindControl<Image>("Picture")!;
        Assert.InRange(fit, 0.1, 0.99);
        Assert.True(dialog.FindControl<Avalonia.Controls.Primitives.ToggleButton>("FitButton")!.IsChecked);

        dialog.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.None);
        Assert.Equal((1, 3000), (dialog.Zoom, picture.Width * dialog.RenderScaling));
        dialog.KeyPressQwerty(PhysicalKey.Equal, RawInputModifiers.None);
        Assert.Equal(1.25, dialog.Zoom);
        Assert.True(dialog.FindControl<ScrollViewer>("PictureArea")!.Offset.X > 0);
        for (int i = 0; i < 30; i++)
        {
            dialog.KeyPressQwerty(PhysicalKey.Minus, RawInputModifiers.None);
        }

        Assert.Equal(0.05, dialog.Zoom, 3);
        dialog.KeyPressQwerty(PhysicalKey.Digit0, RawInputModifiers.None);
        Assert.Equal(fit, dialog.Zoom);
        dialog.Close();
    }

    [AvaloniaFact]
    public void Other_apps_are_offered_on_a_Mac()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The other systems do not tell.");
        Assert.NotEmpty(SystemApps.For("a.txt"));
        Assert.All(SystemApps.For("a.txt"), a => Assert.True(Directory.Exists(a.Path)));
        Assert.Empty(SystemApps.For("no-extension"));
    }

    [AvaloniaFact]
    public void Selected_lines_are_copied_in_order()
    {
        var dialog = new PreviewDialog(Load("a.txt", "1\n2\n3"u8.ToArray()));
        dialog.Show();
        Assert.Equal(string.Join(Environment.NewLine, "1", "2", "3"), dialog.SelectedText);
        var list = dialog.FindControl<ListBox>("LineList")!;
        list.Selection.Select(2);
        list.Selection.Select(0);
        Assert.Equal(string.Join(Environment.NewLine, "1", "3"), dialog.SelectedText);
        dialog.Close();
    }

    [Fact]
    public async Task Comments_are_part_of_the_details()
    {
        string path = CreateZip("a.zip", ("a.txt", [1]), ("b.txt", [2]));
        using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            zip.Comment = "From the archive";
            zip.GetEntry("b.txt")!.Comment = "From the file";
        }

        await ViewModel.OpenPathAsync(path);
        Assert.Equal("From the archive", ViewModel.Details.Comment);
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        Assert.False(ViewModel.Details.HasComment);
        ViewModel.SelectedItems = [ViewModel.Items[1]];
        Assert.Equal("From the file", ViewModel.Details.Comment);
    }

    private static byte[] ZipBytes(string name)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using Stream entry = zip.CreateEntry(name).Open();
            entry.WriteByte(1);
        }

        return stream.ToArray();
    }
}