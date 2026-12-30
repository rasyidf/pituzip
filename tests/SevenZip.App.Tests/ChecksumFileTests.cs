using System.Security.Cryptography;
using System.Text;

using SevenZip.App.Services;

namespace SevenZip.App.Tests;

/// <summary>Writing lists of checksums and checking files against them.</summary>
public sealed class ChecksumFileTests : AppTestBase
{
    private string WriteFile(string name, string content)
    {
        string path = Path.Combine(Home, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static string Sha256(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private async Task SelectAsync(params string[] names)
    {
        await Start.RefreshAsync();
        Start.SelectedItems = [.. names.Select(n => Start.Items.Single(i => i.Name == n))];
    }

    private ChecksumState[] Check(string list) =>
        [.. ChecksumFile.Check(list, ChecksumFile.Read(list), ViewModel.Extensions.Checksums,
            cancellationToken: TestContext.Current.CancellationToken).Select(r => r.State)];

    [Fact]
    public async Task Creates_a_list_and_finds_what_changed()
    {
        WriteFile("a.zip", "a");
        string b = WriteFile("b.zip", "b");
        await SelectAsync("a.zip", "b.zip");
        await ViewModel.CreateChecksumFileCommand.ExecuteAsync(null);

        string list = Path.Combine(Home, "home.sha256");
        Assert.Equal($"{Sha256("a")}  a.zip\n{Sha256("b")}  b.zip\n", File.ReadAllText(list));
        Assert.Equal("Created home.sha256 for 2 files", ViewModel.Status);

        await SelectAsync("home.sha256");
        await ViewModel.CheckChecksumFileCommand.ExecuteAsync(null);
        Assert.Equal("All 2 files match home.sha256.", Dialogs.Messages[^1]);

        File.WriteAllText(b, "c");
        await ViewModel.OpenDiskItemCommand.ExecuteAsync(Start.SelectedItems[0]);
        Assert.Equal("1 of 2 files match home.sha256. Problems:", Dialogs.Messages[^1]);
        Assert.StartsWith("b.zip: different content", Assert.Single(Dialogs.LastDetails));
    }

    [Fact]
    public async Task An_open_archive_gets_a_list_of_its_own_that_is_found_again()
    {
        string path = CreateZip("a.zip", ("x", [1]));
        await ViewModel.OpenPathAsync(path);
        await ViewModel.CreateChecksumFileCommand.ExecuteAsync(null);
        Assert.True(File.Exists(path + ".sha256"));
        await ViewModel.CheckChecksumFileCommand.ExecuteAsync(null);
        Assert.Equal("a.zip matches a.zip.sha256.", Dialogs.Messages[^1]);

        Dialogs.Confirm = false;
        File.WriteAllText(path + ".sha256", "mine");
        await ViewModel.CreateChecksumFileCommand.ExecuteAsync(null);
        Assert.Equal("mine", File.ReadAllText(path + ".sha256"));
    }

    [Fact]
    public void Reads_the_forms_that_other_tools_write()
    {
        WriteFile("a b.txt", "a");
        WriteFile("sub/c.txt", "c");
        string md5 = Convert.ToHexString(MD5.HashData("a"u8));
        string list = WriteFile("SHA256SUMS", $"""
            -----BEGIN PGP SIGNED MESSAGE-----
            Hash: SHA256

            # a comment
            {Sha256("a")}  a b.txt
            {Sha256("a").ToUpperInvariant()} *a b.txt
            {Sha256("c")} ./sub/c.txt
            SHA256 (sub/c.txt) = {Sha256("c")}
            {md5}  a b.txt
            SHA3-256 (a b.txt) = {Sha256("a")}
            {Sha256("a")}  gone.txt
            """.ReplaceLineEndings("\r\n"));
        Assert.Equal(
            [
                ChecksumState.Match, ChecksumState.Match, ChecksumState.Match, ChecksumState.Match, ChecksumState.Match,
                ChecksumState.UnknownAlgorithm, ChecksumState.Missing,
            ], Check(list));
    }

    [Fact]
    public void A_checksum_alone_belongs_to_the_file_the_list_is_named_after()
    {
        WriteFile("a.zip", "a");
        Assert.Equal([ChecksumState.Match], Check(WriteFile("a.zip.sha256", Sha256("a") + "\n")));
    }

    [Fact]
    public void Files_outside_the_folder_are_not_read()
    {
        File.WriteAllText(Path.Combine(Root, "secret"), "a");
        string absolute = Path.Combine(Root, "secret");
        Assert.Equal([ChecksumState.Outside, ChecksumState.Outside],
            Check(WriteFile("x.sha256", $"{Sha256("a")}  ../secret\n{Sha256("a")}  {absolute}\n")));
    }

    [Fact]
    public void Odd_names_survive()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string file = WriteFile("a\\n\nb", "x");
        string list = Path.Combine(Home, "x.sha256");
        ChecksumFile.Create(list, [file], ViewModel.Extensions.Checksums.Single(c => c.Id == "sha256"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal($"\\{Sha256("x")}  a\\\\n\\nb\n", File.ReadAllText(list));
        Assert.Equal([ChecksumState.Match], Check(list));
    }

    [Theory]
    [InlineData("a.zip.sha256", true)]
    [InlineData("SHA256SUMS", true)]
    [InlineData("sha512sums.txt", true)]
    [InlineData("a.md5sum", true)]
    [InlineData("notes.txt", false)]
    public void Knows_usual_names(string name, bool expected) => Assert.Equal(expected, ChecksumFile.HasUsualName(name));
}