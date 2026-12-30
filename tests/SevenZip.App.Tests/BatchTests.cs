using System.Text;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.Tests;

/// <summary>Extracting and testing several archives at once.</summary>
public sealed class BatchTests : AppTestBase
{
    private static byte[] Text(string value) => Encoding.UTF8.GetBytes(value);

    private void Select(params string[] paths) =>
        Start.SelectedItems = [.. paths.Select(p => new DiskItem(p, Directory.Exists(p), 1, DateTime.UtcNow))];

    private string Damaged(string name)
    {
        string path = CreateZip(name, ("bad.txt", Text("content")));
        byte[] bytes = File.ReadAllBytes(path);
        bytes[bytes.AsSpan().IndexOf("content"u8)] ^= 1;
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private string Locked(string name)
    {
        string source = Path.Combine(Root, "locked.txt");
        File.WriteAllText(source, "locked");
        string path = Path.Combine(Root, name);
        SevenZipLibrary library = SevenZipLibrary.Load();
        library.Create(path, SourceScan.Run([source], cancellationToken: TestContext.Current.CancellationToken).Items,
            new CreateOptions(library.Formats.Single(f => f.Name == "7z")) { Password = Password, EncryptNames = true },
            cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }

    [Fact]
    public async Task Extracts_each_archive_to_its_own_folder()
    {
        string first = CreateZip("a.zip", ("x.txt", Text("1")));
        Directory.CreateDirectory(Path.Combine(Root, "other"));
        string second = CreateZip("other/a.zip", ("x.txt", Text("2")));
        Select(first, second);
        Assert.Equal("Extract (2)…", Start.ExtractLabel);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip) { OpenFolder = true };
        await ViewModel.ExtractSelectedCommand.ExecuteAsync(null);

        Assert.Equal(Root, Dialogs.SuggestedDestination);
        Assert.Equal(["a (2)/x.txt", "a/x.txt"], OutputFiles());
        Assert.Equal($"Extracted 2 archives to {Output}", ViewModel.Status);
        Assert.Equal([Output], Dialogs.Revealed);
        Assert.Empty(Dialogs.Messages);
        Assert.False(ViewModel.HasArchive);
        Assert.Equal("PituZip", ViewModel.Title);
        Assert.Empty(Start.Recent);
    }

    [Fact]
    public async Task Never_shows_the_archives_it_works_on()
    {
        bool shown = false;
        ViewModel.PropertyChanged += (_, _) => shown |= ViewModel.HasArchive;
        Select(CreateZip("a.zip", ("x", [1])), CreateZip("b.zip", ("x", [1])));
        await ViewModel.TestSelectedCommand.ExecuteAsync(null);
        Assert.Equal("Tested 2 archives, no problems found", ViewModel.Status);
        Assert.False(shown);

        await ViewModel.OpenPathAsync(Path.Combine(Root, "a.zip"));
        Assert.True(ViewModel.HasArchive);
    }

    [Fact]
    public async Task Goes_on_after_bad_archives_and_reports_them_together()
    {
        string text = Path.Combine(Root, "notes.txt");
        File.WriteAllText(text, "no archive");
        Select(Damaged("bad.zip"), text, Locked("secret.7z"), CreateZip("good.zip", ("x.txt", Text("1"))));
        Dialogs.Passwords.Enqueue(null);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.ExtractSelectedCommand.ExecuteAsync(null);

        Assert.Equal(["good/x.txt"], OutputFiles());
        Assert.Equal("Extracted 1 of 4 archives without problems", ViewModel.Status);
        Assert.Single(Dialogs.Messages);
        Assert.Collection(Dialogs.LastDetails,
            d => Assert.StartsWith("bad.zip: bad.txt: damaged data", d),
            d => Assert.StartsWith("notes.txt: ", d),
            d => Assert.Equal("secret.7z: skipped, because it needs a password", d));
    }

    [Fact]
    public async Task One_password_from_the_dialog_is_tried_on_all()
    {
        Select(Locked("a.7z"), Locked("b.7z"));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip) { Password = Password };
        await ViewModel.ExtractSelectedCommand.ExecuteAsync(null);
        Assert.True(Dialogs.OfferedPassword);
        Assert.Empty(Dialogs.PasswordPrompts);
        Assert.Equal(["a/locked.txt", "b/locked.txt"], OutputFiles());
    }

    [Fact]
    public async Task Stopping_ends_the_whole_batch()
    {
        string archive = CreateZip("a.zip", ("x.txt", Text("1")));
        Directory.CreateDirectory(Path.Combine(Output, "a"));
        File.WriteAllText(Path.Combine(Output, "a", "x.txt"), "mine");
        Select(archive, CreateZip("b.zip", ("x.txt", Text("1"))));
        Dialogs.OverwriteAnswers.Enqueue(null);
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Ask) { OpenFolder = true };
        await ViewModel.ExtractSelectedCommand.ExecuteAsync(null);

        Assert.Equal(["a/x.txt"], OutputFiles());
        Assert.StartsWith("Cancelled.", ViewModel.Status);
        Assert.Empty(Dialogs.Revealed);
        Assert.False(ViewModel.HasArchive);
    }

    [Fact]
    public async Task Parts_of_one_archive_count_as_one()
    {
        string zip = CreateZip("a.zip", ("x.txt", new byte[3000]));
        byte[] bytes = File.ReadAllBytes(zip);
        File.Delete(zip);
        File.WriteAllBytes(zip + ".001", bytes[..2000]);
        File.WriteAllBytes(zip + ".002", bytes[2000..]);
        string[] parts = [zip + ".002", zip + ".001"];
        Assert.True(ViewModel.CanOpen(parts));
        await ViewModel.OpenPathsAsync(parts);
        Assert.True(ViewModel.HasArchive);
        Assert.Null(Dialogs.SuggestedDestination);
    }

    [Fact]
    public async Task Files_given_to_the_app_are_opened_checked_or_extracted()
    {
        string a = CreateZip("a.zip", ("x.txt", Text("1")));
        string b = CreateZip("b.zip", ("x.txt", Text("1")));
        string text = Path.Combine(Root, "notes.txt");
        File.WriteAllText(text, "x");
        Assert.True(ViewModel.CanOpen([text]));
        Assert.True(ViewModel.CanOpen([a, b]));
        Assert.False(ViewModel.CanOpen([a, text]));
        Assert.False(ViewModel.CanOpen([a, Root]));
        Assert.False(ViewModel.CanOpen([]));

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.OpenPathsAsync([a, b]);
        Assert.Equal(["a/x.txt", "b/x.txt"], OutputFiles());

        await ViewModel.OpenPathsAsync([a]);
        Assert.True(ViewModel.HasArchive);
        await ViewModel.OpenPathsAsync([]);
        Assert.True(ViewModel.HasArchive);
    }
}