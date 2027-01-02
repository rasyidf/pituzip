using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>What happens after extracting and compressing: showing the folder, and moving what is no longer needed to the trash.</summary>
public sealed class WhenDoneTests : AppTestBase
{
    private void Select(params string[] paths) =>
        Start.SelectedItems = [.. paths.Select(p => new DiskItem(p, false, 1, DateTime.UtcNow))];

    private ExtractRequest Request(TrashMode trash, OverwriteMode overwrite = OverwriteMode.Skip) => new(Output, overwrite) { TrashArchive = trash };

    private async Task ExtractOpen(string path, ExtractRequest request)
    {
        await ViewModel.OpenPathAsync(path);
        Dialogs.Extract = request;
        await ViewModel.ExtractCommand.ExecuteAsync(null);
    }

    private string CreateArchive(string name, string format, params string[] files)
    {
        string[] sources = [.. files.Select(f => Path.Combine(Root, "src", f))];
        Directory.CreateDirectory(Path.Combine(Root, "src"));
        Array.ForEach(sources, s => File.WriteAllText(s, "text"));
        string path = Path.Combine(Root, name);
        SevenZipLibrary library = SevenZipLibrary.Load();
        library.Create(path, SourceScan.Run(sources, cancellationToken: TestContext.Current.CancellationToken).Items,
            new CreateOptions(library.Formats.Single(f => f.Name == format)), cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }

    [Fact]
    public void Nothing_happens_unless_it_was_chosen()
    {
        Assert.Equal((TrashMode.Never, TrashMode.Never, false, false),
            (Settings.TrashArchives, Settings.TrashOriginals, Settings.OpenAfterExtract, Settings.ShowAfterCreate));
        Settings.TrashArchives = TrashMode.Ask;
        Settings.TrashOriginals = TrashMode.Always;
        Settings.ShowAfterCreate = true;
        var stored = new AppSettings(SettingsPath);
        Assert.Equal((TrashMode.Ask, TrashMode.Always, true), (stored.TrashArchives, stored.TrashOriginals, stored.ShowAfterCreate));
    }

    [Theory]
    [InlineData(TrashMode.Never, true, 0, false)]
    [InlineData(TrashMode.Ask, true, 1, true)]
    [InlineData(TrashMode.Ask, false, 1, false)]
    [InlineData(TrashMode.Always, false, 0, true)]
    public async Task The_archive_goes_to_the_trash_as_chosen(TrashMode mode, bool yes, int questions, bool goes)
    {
        string archive = CreateZip("a.zip", ("x.txt", [1]), ("y/z.txt", [2]));
        Dialogs.Confirm = yes;
        await ExtractOpen(archive, Request(mode));
        Assert.Equal(["x.txt", "y/z.txt"], OutputFiles());
        Assert.Equal(questions, Dialogs.Confirmations.Count);
        Assert.Equal(goes ? [archive] : [], Dialogs.Trashed);
        Assert.Equal(!goes, ViewModel.HasArchive);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal(goes, ViewModel.Status.EndsWith("is in the trash", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_archive_stays_if_only_a_selection_was_extracted()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("x.txt", [1]), ("y.txt", [2])));
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        Dialogs.Extract = Request(TrashMode.Always);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        AssertKept();
    }

    [Fact]
    public async Task The_archive_stays_if_a_filter_left_something_out()
    {
        await ExtractOpen(CreateZip("a.zip", ("x.txt", [1]), ("y.jpg", [2])), Request(TrashMode.Always) with { Include = "*.txt" });
        AssertKept();
    }

    [Theory]
    [InlineData(OverwriteMode.Skip, false)]
    [InlineData(OverwriteMode.Overwrite, true)]
    public async Task The_archive_stays_if_a_file_was_skipped(OverwriteMode overwrite, bool goes)
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "x.txt"), "mine");
        await ExtractOpen(CreateZip("a.zip", ("x.txt", [1])), Request(TrashMode.Always, overwrite));
        Assert.Equal(goes ? 1 : 0, Dialogs.Trashed.Count);
    }

    [Theory]
    [InlineData(TrashMode.Ask)]
    [InlineData(TrashMode.Always)]
    public async Task The_archive_stays_if_something_is_damaged(TrashMode mode)
    {
        string path = CreateZip("a.zip", ("bad.txt", "content"u8.ToArray()));
        byte[] bytes = File.ReadAllBytes(path);
        bytes[bytes.AsSpan().IndexOf("content"u8)] ^= 1;
        File.WriteAllBytes(path, bytes);
        await ExtractOpen(path, Request(mode));
        Assert.Empty(Dialogs.Trashed);
        Assert.Empty(Dialogs.Confirmations);
    }

    [Fact]
    public async Task The_archive_stays_if_its_end_is_missing()
    {
        string path = CreateArchive("a.tar", "tar", "x.txt", "y.txt");
        File.WriteAllBytes(path, File.ReadAllBytes(path)[..1100]);
        await ExtractOpen(path, Request(TrashMode.Always));
        Assert.Empty(Dialogs.Trashed);
    }

    [Fact]
    public async Task The_archive_stays_if_two_names_differ_only_in_case()
    {
        await ExtractOpen(CreateZip("a.zip", ("x.txt", [1]), ("X.txt", [2])), Request(TrashMode.Always, OverwriteMode.Overwrite));
        Assert.Empty(Dialogs.Trashed);
    }

    [Fact]
    public async Task The_archive_stays_if_a_file_may_have_taken_its_place()
    {
        string path = CreateZip("a.zip", ("a.zip", [1]));
        await ExtractOpen(path, Request(TrashMode.Always) with { Destination = Output });
        Assert.Empty(Dialogs.Trashed);
    }

    [Fact]
    public async Task An_archive_inside_another_does_not_take_that_one_along()
    {
        string inner = CreateZip("inner.zip", ("x.txt", [1]));
        await ViewModel.OpenPathAsync(CreateZip("outer.zip", ("inner.zip", File.ReadAllBytes(inner)), ("other.txt", [1])));
        await ViewModel.OpenItemCommand.ExecuteAsync(ViewModel.Items.Single(i => i.Name == "inner.zip"));
        Assert.True(ViewModel.IsNested);
        Dialogs.Extract = Request(TrashMode.Always);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        AssertKept();
    }

    [Fact]
    public async Task All_parts_go_together()
    {
        string zip = CreateZip("a.zip", ("x.txt", new byte[3000]));
        byte[] bytes = File.ReadAllBytes(zip);
        File.Delete(zip);
        string[] parts = [zip + ".001", zip + ".002"];
        File.WriteAllBytes(parts[0], bytes[..^50]);
        File.WriteAllBytes(parts[1], bytes[^50..]);
        await ExtractOpen(parts[0], Request(TrashMode.Always));
        Assert.Equal(parts, Dialogs.Trashed);
    }

    [Fact]
    public async Task A_problem_with_the_trash_is_shown()
    {
        string archive = CreateZip("a.zip", ("x.txt", [1]));
        Dialogs.TrashProblem = "no trash here";
        await ExtractOpen(archive, Request(TrashMode.Always));
        Assert.Equal(["no trash here"], Dialogs.Messages);
        Assert.True(File.Exists(archive));
        Assert.DoesNotContain("in the trash", ViewModel.Status);
    }

    [Fact]
    public async Task Several_archives_ask_once_and_only_whole_ones_go()
    {
        string a = CreateZip("a.zip", ("x.txt", [1])), b = CreateZip("b.zip", ("x.txt", [1])), bad = Path.Combine(Root, "notes.txt");
        File.WriteAllText(bad, "no archive");
        Select(a, bad, b);
        Dialogs.Extract = Request(TrashMode.Ask);
        await ViewModel.ExtractSelectedCommand.ExecuteAsync(null);
        Assert.Contains("2 archives", Assert.Single(Dialogs.Confirmations));
        Assert.Equal([a, b], Dialogs.Trashed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Extracting_without_a_dialog_follows_the_settings(bool ownFolder)
    {
        string archive = CreateZip("a.zip", ("x.txt", [1]));
        Settings.OpenAfterExtract = true;
        Settings.TrashArchives = TrashMode.Always;
        Select(archive);
        await (ownFolder ? ViewModel.ExtractToFolderCommand : ViewModel.ExtractBesideCommand).ExecuteAsync(null);
        string folder = ownFolder ? Path.Combine(Root, "a") : Root;
        Assert.True(File.Exists(Path.Combine(folder, "x.txt")));
        Assert.Equal([folder], Dialogs.Revealed);
        Assert.Equal([archive], Dialogs.Trashed);
    }

    [Theory]
    [InlineData(TrashMode.Never, true, 0, false)]
    [InlineData(TrashMode.Ask, true, 1, true)]
    [InlineData(TrashMode.Ask, false, 1, false)]
    [InlineData(TrashMode.Always, false, 0, true)]
    public async Task Compressing_without_a_dialog_follows_the_settings(TrashMode mode, bool yes, int questions, bool goes)
    {
        string file = Path.Combine(Root, "x.txt");
        File.WriteAllText(file, "text");
        Settings.TrashOriginals = mode;
        Settings.ShowAfterCreate = true;
        Dialogs.Confirm = yes;
        Select(file);
        await ViewModel.CompressQuicklyCommand.ExecuteAsync(null);
        string archive = Assert.Single(Dialogs.Revealed);
        Assert.True(File.Exists(archive));
        Assert.Equal(questions, Dialogs.Confirmations.Count);
        Assert.Equal(goes ? [file] : [], Dialogs.Trashed);
        Assert.Empty(Dialogs.Messages);
    }

    [AvaloniaFact]
    public void The_dialogs_start_with_the_settings_at_every_level()
    {
        foreach (ControlLevel level in Enum.GetValues<ControlLevel>())
        {
            Settings.Level = level;
            foreach (TrashMode mode in Enum.GetValues<TrashMode>())
            {
                Settings.TrashArchives = Settings.TrashOriginals = mode;
                var extract = new ExtractDialog(Output, "x", Settings);
                extract.Show();
                Assert.Equal(mode == TrashMode.Always, extract.FindControl<CheckBox>("TrashBox")!.IsChecked);
                Assert.True(extract.FindControl<CheckBox>("TrashBox")!.IsEffectivelyVisible);
                extract.Close();

                extract = new ExtractDialog(Output, "x", Settings, fromLink: true);
                extract.Show();
                Assert.False(extract.FindControl<CheckBox>("TrashBox")!.IsChecked);
                Assert.False(extract.FindControl<CheckBox>("TrashBox")!.IsEnabled);
                extract.Close();

                var compress = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
                compress.Show();
                CompressRequest request = compress.CreateRequest();
                Assert.Equal((mode == TrashMode.Always, mode == TrashMode.Ask), (request.DeleteOriginals, request.AskAboutOriginals));
                Assert.True(compress.FindControl<CheckBox>("TrashBox")!.IsEffectivelyVisible);
                Assert.True(compress.FindControl<CheckBox>("ShowBox")!.IsEffectivelyVisible);
                compress.FindControl<CheckBox>("ShowBox")!.IsChecked = true;
                Assert.True(compress.CreateRequest().ShowWhenDone);
                compress.Close();
            }
        }
    }

    [Theory]
    [InlineData("a.zip", "ZIP")]
    [InlineData("A.7Z", "7Z")]
    [InlineData("a.rar", "RAR")]
    [InlineData("a.tar", "TAR")]
    [InlineData("a.tar.gz", "GZ")]
    [InlineData("a.tgz", "GZ")]
    [InlineData("a.txz", "XZ")]
    [InlineData("a.bz2", "BZ2")]
    [InlineData("a.tar.zst", "ZST")]
    [InlineData("a.iso", null)]
    [InlineData("zip", null)]
    public void Common_formats_have_a_label(string name, string? text) => Assert.Equal(text, ArchiveLabel.Of(name)?.Text);

    [AvaloniaFact]
    public void Labels_can_be_read_in_both_themes()
    {
        static double Luminance(Color c)
        {
            static double Linear(byte v) => v / 255.0 is var x && x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }

        static double Contrast(Color a, Color b) =>
            (Math.Max(Luminance(a), Luminance(b)) + 0.05) / (Math.Min(Luminance(a), Luminance(b)) + 0.05);

        foreach (string name in new[] { "a.zip", "a.7z", "a.rar", "a.tar", "a.gz", "a.xz", "a.bz2", "a.zst" })
        {
            string key = ArchiveLabel.Of(name)!.Brush;
            foreach ((ThemeVariant theme, Color page) in new[] { (ThemeVariant.Light, Colors.White), (ThemeVariant.Dark, Color.Parse("#2B2B2B")) })
            {
                Assert.True(Application.Current!.TryGetResource(key, theme, out object? brush));
                Color color = ((ISolidColorBrush)brush!).Color;
                Assert.True(Contrast(color, Colors.White) >= 4.5, $"{key}: letters");
                Assert.True(Contrast(color, page) >= 3, $"{key}: {theme}");
            }
        }
    }

    private void AssertKept()
    {
        Assert.Empty(Dialogs.Trashed);
        Assert.Empty(Dialogs.Messages);
        Assert.Contains("The archive was kept", ViewModel.Status);
    }
}