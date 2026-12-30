using System.Diagnostics;

using SevenZip.App.Services;
using SevenZip.App.ViewModels;
using SevenZip.Engine;

namespace SevenZip.App.Tests;

/// <summary>The whole way of an archive with the built-in age encryption: create, check, close and open again.</summary>
public sealed class AgeArchiveTests : AppTestBase
{
    private const string AgePassword = "pässword with spaces";

    private MainWindowViewModel CreateApp() =>
        new(Dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()), CreateStartPage(), Settings);

    private async Task<string> Create(string name, string format, string source)
    {
        using MainWindowViewModel app = CreateApp();
        Dialogs.PathsToPick = [source];
        Dialogs.Compress = new CompressRequest(Path.Combine(Output, name), format, CompressionStrength.Normal, AgePassword, false)
        {
            OuterEncryption = "age",
            TestAfterCreate = true,
        };
        await app.NewFromFoldersCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Messages);
        Assert.Empty(Dialogs.PasswordPrompts);
        Assert.Contains("no problems found", app.Status);
        if (format == "7z")
        {
            Assert.Equal("This archive is encrypted. Extract it first to change it", app.EditTip);
        }

        return Path.Combine(Output, name + ".age");
    }

    [Theory]
    [InlineData("photos.7z", "7z")]
    [InlineData("photos.tar.gz", "tar.gz")]
    public async Task A_created_archive_opens_again(string name, string format)
    {
        string source = Directory.CreateDirectory(Path.Combine(Root, "photos")).FullName;
        File.WriteAllText(Path.Combine(source, "a.txt"), "secret text");
        string path = await Create(name, format, source);

        // Only the encrypted file is left, and nothing in it is readable.
        Assert.Equal([path], Directory.GetFileSystemEntries(Output));
        Assert.DoesNotContain("a.txt", File.ReadAllText(path));

        using MainWindowViewModel app = CreateApp();
        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(AgePassword);
        await app.OpenPathAsync(path);
        Assert.Equal([false, true], Dialogs.PasswordPrompts);
        Assert.Equal(["photos"], app.Items.Select(i => i.Name));

        string target = Path.Combine(Root, "extracted");
        Dialogs.Extract = new ExtractRequest(target, OverwriteMode.Skip);
        await app.ExtractCommand.ExecuteAsync(null);
        Assert.Equal("secret text", File.ReadAllText(Path.Combine(target, "photos", "a.txt")));
        Assert.Empty(Dialogs.Messages);
    }

    [Fact]
    public async Task The_mark_of_a_download_goes_through_all_layers()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Reads the mark with a tool of macOS.");
        string source = Directory.CreateDirectory(Path.Combine(Root, "photos")).FullName;
        File.WriteAllText(Path.Combine(source, "a.command"), "echo");
        string path = await Create("photos.tar.gz", "tar.gz", source);
        await Xattr("-w", "com.apple.quarantine", "0083;65000000;Safari;", path);

        using MainWindowViewModel app = CreateApp();
        Dialogs.Passwords.Enqueue(AgePassword);
        await app.OpenPathAsync(path);
        app.NavigateCommand.Execute(app.Items[0]);
        app.SelectedItems = [app.Items[0]];
        await app.OpenInDefaultAppCommand.ExecuteAsync(null);
        Assert.Equal("0083;65000000;Safari;", await Xattr("-p", "com.apple.quarantine", Assert.Single(Dialogs.OpenedFiles)));
    }

    private static async Task<string> Xattr(params string[] arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo("/usr/bin/xattr", arguments) { RedirectStandardOutput = true })!;
        string output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return output.Trim();
    }

    [Fact]
    public async Task Opens_a_file_of_another_program_and_explains_a_damaged_one()
    {
        string original = Path.Combine(AppContext.BaseDirectory, "Fixtures", "age-js.zip.age");
        using MainWindowViewModel app = CreateApp();
        Dialogs.Passwords.Enqueue("test-password");
        await app.OpenPathAsync(original);
        Assert.Empty(Dialogs.Messages);
        Assert.Single(app.Items);

        byte[] damaged = File.ReadAllBytes(original);
        damaged[^1] ^= 1;
        string path = Path.Combine(Root, "damaged.zip.age");
        File.WriteAllBytes(path, damaged);
        Dialogs.Passwords.Enqueue("test-password");
        await app.OpenPathAsync(path);
        Assert.Contains("damaged.zip.age is damaged or not supported", Assert.Single(Dialogs.Messages));
        Assert.StartsWith("age-js.zip.age", app.Title);
    }
}