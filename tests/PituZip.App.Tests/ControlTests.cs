using Avalonia.Controls;
using Avalonia.Headless.XUnit;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>More formats, extract options, columns, the flat view and checksums, through the view model.</summary>
public sealed class ControlTests : AppTestBase
{
    private string Write(string name, int size = 5000)
    {
        string path = Path.Combine(Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [.. Enumerable.Range(0, size).Select(i => (byte)(i * 31 % 251))]);
        return path;
    }

    private async Task Create(CompressRequest request, params string[] paths)
    {
        Dialogs.PathsToPick = paths;
        Dialogs.Compress = request;
        await ViewModel.NewFromFilesCommand.ExecuteAsync(null);
    }

    private static CompressRequest Request(string path, string format) => new(path, format, CompressionStrength.Fast, null, false);

    [Theory]
    [InlineData("tar.gz")]
    [InlineData("tar.xz")]
    [InlineData("tar.bz2")]
    [InlineData("tar.zst")]
    [InlineData("wim")]
    public async Task Creates_and_extracts_more_formats(string format)
    {
        await Create(Request(Path.Combine(Root, "new." + format), format), Write("in/a.txt"), Write("in/b.txt"));
        Assert.Empty(Dialogs.Messages);
        Assert.Equal("Compressed 2 items into new." + format, ViewModel.Status);
        Assert.Equal(["a.txt", "b.txt"], ViewModel.Items.Select(i => i.Name));

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(["a.txt", "b.txt"], OutputFiles());
        Assert.Equal(File.ReadAllBytes(Path.Combine(Root, "in", "a.txt")), File.ReadAllBytes(Path.Combine(Output, "a.txt")));
    }

    [Theory]
    [InlineData("gz")]
    [InlineData("xz")]
    [InlineData("bz2")]
    [InlineData("zst")]
    public async Task Single_file_formats_take_one_file(string format)
    {
        string file = Write("notes.txt");
        await Create(Request($"{file}.{format}", format), file);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal("notes.txt", Assert.Single(ViewModel.Items).Name);
        ViewModel.CloseCommand.Execute(null);

        await Create(Request(Path.Combine(Root, "two." + format), format), file, Write("b.txt"));
        Assert.Single(Dialogs.Messages);
        Assert.False(File.Exists(Path.Combine(Root, "two." + format)));
    }

    [Fact]
    public async Task Split_archives_open_from_their_first_part_and_are_replaced_as_a_whole()
    {
        string file = Path.Combine(Root, "random.bin");
        byte[] content = new byte[300_000];
        new Random(1).NextBytes(content);
        File.WriteAllBytes(file, content);
        string path = Path.Combine(Root, "new.7z");
        await Create(Request(path, "7z") with { VolumeBytes = 100_000, TestAfterCreate = true }, file);
        Assert.Empty(Dialogs.Messages);
        Assert.Contains("Tested", ViewModel.Status);
        Assert.Equal(4, Directory.GetFiles(Root, "new.7z.*").Length);
        Assert.False(File.Exists(path));

        await Create(Request(path, "7z") with { VolumeBytes = 200_000 }, file);
        Assert.Contains("new.7z.001 already exists", Assert.Single(Dialogs.Confirmations));
        Assert.Equal(2, Directory.GetFiles(Root, "new.7z.*").Length);

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(content, File.ReadAllBytes(Path.Combine(Output, "random.bin")));
    }

    [Fact]
    public async Task The_open_archive_comes_back_if_it_cannot_be_replaced()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Needs a folder that cannot be written to.");
            return;
        }

        string folder = Directory.CreateDirectory(Path.Combine(Root, "fixed")).FullName;
        string path = Path.Combine(folder, "a.zip");
        File.Move(CreateZip("a.zip", ("docs/one.txt", [1])), path);
        await ViewModel.OpenPathAsync(path);
        ViewModel.NavigateCommand.Execute(ViewModel.Items[0]);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            await Create(Request(path, "zip"), Write("b.txt"));
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Assert.Single(Dialogs.Messages);
        Assert.Equal("one.txt", Assert.Single(ViewModel.Items).Name);
    }

    [Fact]
    public async Task Extract_options_choose_folders_and_names()
    {
        string path = CreateZip("a.zip", ("top/docs/one.txt", [1]), ("top/docs/two.tmp", [2]), ("top/three.txt", [3]));
        await ViewModel.OpenPathAsync(path);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip) { Paths = PathMode.None, Include = "*.txt" };
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(["one.txt", "three.txt"], OutputFiles());

        Directory.Delete(Output, true);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip) { Exclude = "docs" };
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(["top/three.txt"], OutputFiles());

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip) { Include = "*.png" };
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Contains("fits the patterns", Assert.Single(Dialogs.Messages));

        string destination = Path.Combine(Output, "top");
        Dialogs.Extract = new ExtractRequest(destination, OverwriteMode.Overwrite) { AvoidDuplicateRoot = true };
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(destination, "docs", "one.txt")));
        Assert.False(Directory.Exists(Path.Combine(destination, "top")));
    }

    [AvaloniaFact]
    public async Task Existing_files_are_asked_about_until_the_answer_is_for_all()
    {
        string path = CreateZip("a.zip", ("a.txt", [1]), ("b.txt", [1]), ("c.txt", [1]));
        Directory.CreateDirectory(Output);
        foreach (string name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            File.WriteAllBytes(Path.Combine(Output, name), [9]);
        }

        await ViewModel.OpenPathAsync(path);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Ask);
        Dialogs.OverwriteAnswers.Enqueue(new OverwriteAnswer(OverwriteMode.Skip, false));
        Dialogs.OverwriteAnswers.Enqueue(new OverwriteAnswer(OverwriteMode.Overwrite, true));
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.OverwriteAnswers);
        Assert.Equal([9, 1, 1], OutputFiles().Select(f => File.ReadAllBytes(Path.Combine(Output, f))[0]));

        // No answer stops, and leaves the rest alone.
        File.WriteAllBytes(Path.Combine(Output, "b.txt"), [9]);
        Dialogs.OverwriteAnswers.Enqueue(null);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(9, File.ReadAllBytes(Path.Combine(Output, "b.txt"))[0]);
        Assert.False(ViewModel.IsBusy);
    }

    [Fact]
    public async Task A_password_from_the_extract_dialog_is_used()
    {
        string path = Path.Combine(Root, "secret.zip");
        await Create(new CompressRequest(path, "zip", CompressionStrength.Fast, Password, false), Write("a.txt"));
        ViewModel.CloseCommand.Execute(null);
        await ViewModel.OpenPathAsync(path);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip) { Password = Password };
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.True(Dialogs.OfferedPassword);
        Assert.Empty(Dialogs.PasswordPrompts);
        Assert.Equal(["a.txt"], OutputFiles());
    }

    [Fact]
    public async Task Flat_view_lists_all_files_below_the_folder()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("docs/one.txt", [1]), ("docs/sub/two.txt", [2]), ("three.txt", [3])));
        ViewModel.ToggleFlatCommand.Execute(null);
        Assert.Equal(["one.txt", "three.txt", "two.txt"], ViewModel.Items.Select(i => i.Name));
        Assert.True(ViewModel.ShowsSeveralFolders);
        Assert.Equal("flat", new AppSettings(SettingsPath).View);
        ViewModel.ToggleFlatCommand.Execute(null);
        Assert.Equal(["docs", "three.txt"], ViewModel.Items.Select(i => i.Name));
        Assert.False(ViewModel.ShowsSeveralFolders);
    }

    [AvaloniaFact]
    public async Task Columns_can_be_switched()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("docs/one.txt", [1]), ("b.txt", [2, 3])));
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        string[] Shown() => [.. grid.Columns.Where(c => c.IsVisible).Select(c => (string)c.Header)];
        string[] before = Shown();
        ListColumn crc = ViewModel.Extensions.Columns.Single(c => c.Id == "crc");
        ViewModel.ToggleColumnCommand.Execute(crc);
        Assert.Equal([crc.Header], Shown().Except(before));
        Assert.Contains("crc", new AppSettings(SettingsPath).Columns!);
        ArchiveNode file = ViewModel.Items.Single(i => i.Name == "b.txt");
        Assert.Equal(8, crc.Text(file).Length);

        ViewModel.ToggleFlatCommand.Execute(null);
        Assert.Contains("Folder", Shown());
        ViewModel.ToggleFlatCommand.Execute(null);
        ViewModel.ToggleColumnCommand.Execute(crc);
        Assert.Equal(before, Shown());
        window.Close();
    }

    [Fact]
    public async Task Checksums_match_published_values()
    {
        // The standard check values for "123456789".
        string path = Path.Combine(Root, "check.txt");
        File.WriteAllText(path, "123456789");
        IReadOnlyList<ChecksumAlgorithm> all = ViewModel.Extensions.Checksums;
        IReadOnlyList<string> values = Checksum.Compute(path, all, null, CancellationToken.None);
        Dictionary<string, string> byId = all.Zip(values).ToDictionary(p => p.First.Id, p => p.Second.ToLowerInvariant());
        Assert.Equal("cbf43926", byId["crc32"]);
        using (var crc = all.Single(a => a.Id == "crc32").Create())
        {
            // In pieces, and again with the same object.
            crc.TransformBlock("1234"u8.ToArray(), 0, 4, null, 0);
            crc.TransformFinalBlock("56789"u8.ToArray(), 0, 5);
            Assert.Equal("CBF43926", Convert.ToHexString(crc.Hash!));
            Assert.Equal("CBF43926", Convert.ToHexString(crc.ComputeHash("123456789"u8.ToArray())));
        }

        Assert.Equal("25f9e794323b453885f5181f1b624d0b", byId["md5"]);
        Assert.Equal("f7c3bc1d808e04732adf679965ccc34ca7ae3441", byId["sha1"]);
        Assert.Equal("15e2b0d3c33891ebb0f1ef609ec419420c20e320ce94c65fbc8c3312448eb225", byId["sha256"]);
        Assert.Equal(128, byId["sha512"].Length);

        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", [1])));
        await ViewModel.AllChecksumsCommand.ExecuteAsync(null);
        Assert.Contains("CRC-32: ", Dialogs.Checksums!.Text);
        Assert.Equal(all.Count, Dialogs.Checksums.Values.Count);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("100 MB", 100L << 20)]
    [InlineData("1.5g", 3L << 29)]
    [InlineData("64k", 64L << 10)]
    public void Volume_sizes_are_read(string text, long? expected)
    {
        Assert.True(VolumeSize.TryParse(text, out long? bytes));
        Assert.Equal(expected, bytes);
    }

    [Theory]
    [InlineData("100")]
    [InlineData("1 KB")]
    [InlineData("-5 MB")]
    [InlineData("99999999999999 TB")]
    [InlineData("MB")]
    public void Bad_volume_sizes_are_refused(string text) => Assert.False(VolumeSize.TryParse(text, out _));

    [Fact]
    public void Volume_presets_are_valid() => Assert.All(VolumeSize.Presets, p => Assert.True(VolumeSize.TryParse(p, out long? b) && b > 0));
}