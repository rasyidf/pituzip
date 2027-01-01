using System.Formats.Tar;

using PituZip.App.Services;
using PituZip.Engine;

namespace PituZip.App.Tests;

/// <summary>Writing archives again in another format, with other compression or another password.</summary>
public sealed class ConvertTests : AppTestBase
{
    private static readonly byte[] Content = [.. Enumerable.Range(0, 5000).Select(i => (byte)(i % 50))];

    private static CompressRequest To(string path, string format, string? password = null) => new(path, format, CompressionStrength.Normal, password, false);

    private async Task Select(params string[] paths)
    {
        ViewModel.ShowExplorerCommand.Execute(null);
        await Start.NavigateAsync(Root);
        Start.SelectedItems = [.. Start.Items.Where(i => paths.Contains(i.Path))];
        Assert.Equal(paths.Length, Start.SelectedItems.Count);
    }

    private static SevenZipArchive Open(string path, string? password = null) => SevenZipLibrary.Load().Open(path, password);

    private void AssertNoLeftovers() => Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(Root), f => f.Contains(".7zpart"));

    [Fact]
    public async Task The_open_archive_is_converted_and_the_new_one_shown()
    {
        string old = CreateZip("a.zip", ("dir/a.txt", Content), ("b.txt", Content), ("empty/", []));
        await ViewModel.OpenPathAsync(old);
        Dialogs.Convert = p => To(p + ".7z", "7z");
        await ViewModel.ConvertCommand.ExecuteAsync(null);

        string created = Path.Combine(Root, "a.7z");
        Assert.Equal([old], Dialogs.OfferedToConvert);
        Assert.Empty(Dialogs.Messages);
        Assert.Empty(Dialogs.Trashed);
        Assert.True(File.Exists(old));
        Assert.StartsWith("a.7z", ViewModel.Title);
        using SevenZipArchive archive = Open(created);
        Assert.Equal(["b.txt", "dir", "dir/a.txt", "empty"], archive.Entries.Select(e => e.Path.Replace('\\', '/')).Order(StringComparer.Ordinal));
        Assert.True(archive.Test(cancellationToken: TestContext.Current.CancellationToken).IsSuccess);
        AssertNoLeftovers();
    }

    [Fact]
    public async Task Several_are_put_beside_the_old_ones_under_free_names()
    {
        string a = CreateZip("a.zip", ("a.txt", Content)), b = CreateZip("b.zip", ("b.txt", Content));
        string taken = Path.Combine(Root, "b.7z");
        File.WriteAllText(taken, "mine");
        await Select(a, b);
        Assert.True(ViewModel.ConvertCommand.CanExecute(null));
        Dialogs.Convert = p => To(p + ".7z", "7z") with { DeleteOriginals = true };
        await ViewModel.ConvertCommand.ExecuteAsync(null);

        Assert.Empty(Dialogs.Messages);
        Assert.Equal([a, b], Dialogs.Trashed);
        Assert.Equal("mine", File.ReadAllText(taken));
        Assert.True(File.Exists(Path.Combine(Root, "a.7z")));
        Assert.True(File.Exists(Path.Combine(Root, "b (2).7z")));
        AssertNoLeftovers();
    }

    [Fact]
    public async Task An_archive_can_take_the_place_of_the_old_one_with_its_comment()
    {
        string path = CreateZip("a.zip", ("a.txt", Content));
        using (SevenZipArchive archive = Open(path))
        {
            archive.SetComment("Kept", cancellationToken: TestContext.Current.CancellationToken);
        }

        await ViewModel.OpenPathAsync(path);
        Dialogs.Convert = p => To(p + ".zip", "zip", Password) with { DeleteOriginals = true };
        await ViewModel.ConvertCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal([path], Dialogs.Trashed);
        using SevenZipArchive changed = Open(path, Password);
        Assert.True(changed.IsEncrypted);
        Assert.Equal("Kept", changed.Comment);
        Assert.True(changed.Test(cancellationToken: TestContext.Current.CancellationToken).IsSuccess);
    }

    [Fact]
    public async Task If_the_trash_does_not_work_both_stay()
    {
        string path = CreateZip("a.zip", ("a.txt", Content));
        byte[] before = File.ReadAllBytes(path);
        await ViewModel.OpenPathAsync(path);
        Dialogs.TrashProblem = "The trash is full";
        Dialogs.Convert = p => To(p + ".zip", "zip") with { DeleteOriginals = true };
        await ViewModel.ConvertCommand.ExecuteAsync(null);
        Assert.Contains("The trash is full", Assert.Single(Dialogs.LastDetails));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.True(File.Exists(Path.Combine(Root, "a (2).zip")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Losing_the_password_needs_a_yes(bool agree)
    {
        string path = Path.Combine(Root, "secret.7z");
        string file = Path.Combine(Root, "a.txt");
        File.WriteAllBytes(file, Content);
        SevenZipLibrary library = SevenZipLibrary.Load();
        library.Create(path, SourceScan.Run([file], cancellationToken: TestContext.Current.CancellationToken).Items,
            new CreateOptions(library.Formats.Single(f => f.Name == "7z")) { Password = Password }, cancellationToken: TestContext.Current.CancellationToken);
        await Select(path);
        Dialogs.Confirm = agree;
        Dialogs.Passwords.Enqueue(Password);
        Dialogs.Convert = p => To(p + ".zip", "zip") with { DeleteOriginals = true };
        await ViewModel.ConvertCommand.ExecuteAsync(null);

        Assert.Contains("secret.7z has a password", Assert.Single(Dialogs.Confirmations));
        Assert.Equal(agree, File.Exists(Path.Combine(Root, "secret.zip")));
        Assert.Equal(agree ? [path] : [], Dialogs.Trashed);
        AssertNoLeftovers();
    }

    [Fact]
    public async Task Links_that_lead_out_are_listed_and_keep_the_old_archive()
    {
        string path = Path.Combine(Root, "links.tar");
        using (var writer = new TarWriter(File.Create(path)))
        {
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream(Content) });
            writer.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, "link") { LinkName = "a.txt" });
            writer.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, "out") { LinkName = "/etc/hosts" });
        }

        await Select(path);
        Dialogs.Convert = p => To(p + ".zip", "zip") with { DeleteOriginals = true };
        await ViewModel.ConvertCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Trashed);
        Assert.Equal(2, Dialogs.LastDetails.Count);
        Assert.True(File.Exists(path));
        using SevenZipArchive archive = Open(Path.Combine(Root, "links.zip"));
        Assert.Equal(["a.txt", "link"], archive.Entries.Select(e => e.Path).Order());
        Assert.True(archive.Entries.Single(e => e.Path == "link").IsLink);
    }

    [Fact]
    public async Task A_damaged_archive_is_not_converted()
    {
        string good = CreateZip("good.zip", ("a.txt", Content)), bad = CreateZip("bad.zip", ("a.txt", Content));
        byte[] bytes = File.ReadAllBytes(bad);
        bytes[200] ^= 0xFF;
        File.WriteAllBytes(bad, bytes);
        await Select(bad, good);
        Dialogs.Convert = p => To(p + ".7z", "7z") with { DeleteOriginals = true };
        await ViewModel.ConvertCommand.ExecuteAsync(null);
        Assert.Equal([good], Dialogs.Trashed);
        Assert.False(File.Exists(Path.Combine(Root, "bad.7z")));
        Assert.True(File.Exists(bad));
        Assert.NotEmpty(Dialogs.Messages);
        AssertNoLeftovers();
    }

    [Fact]
    public async Task Goes_through_a_compressed_tar_and_removes_all_parts()
    {
        string file = Path.Combine(Root, "a.bin");
        File.WriteAllBytes(file, [.. Enumerable.Range(0, 200_000).Select(i => (byte)(i * 31 >> 3))]);
        Dialogs.PathsToPick = [file];
        Dialogs.Compress = To(Path.Combine(Root, "x.tar.gz"), "tar.gz") with { VolumeBytes = 1000 };
        await ViewModel.NewFromFilesCommand.ExecuteAsync(null);
        string first = Path.Combine(Root, "x.tar.gz.001");
        string[] parts = Directory.GetFiles(Root, "x.tar.gz.*");
        Assert.True(parts.Length > 1);
        Dialogs.Convert = p => To(p + ".zip", "zip") with { DeleteOriginals = true };
        await ViewModel.ConvertCommand.ExecuteAsync(null);

        Assert.Equal([first], Dialogs.OfferedToConvert);
        Assert.Equal(parts.Order(), Dialogs.Trashed.Order());
        using SevenZipArchive archive = Open(Path.Combine(Root, "x.zip"));
        Assert.Equal("a.bin", Assert.Single(archive.Entries).Path);
    }

    [Theory]
    [InlineData("a.7z.age", true, false)]
    [InlineData("a.exe", false, true)]
    public async Task Writes_encrypted_and_self_extracting_files(string name, bool outer, bool selfExtracting)
    {
        string path = CreateZip("a.zip", ("a.txt", Content));
        await Select(path);
        Dialogs.Convert = p => To(p + (selfExtracting ? ".exe" : ".7z"), "7z", Password) with { OuterEncryption = outer ? "age" : null, SelfExtracting = selfExtracting };
        await ViewModel.ConvertCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Messages);
        Assert.True(File.Exists(Path.Combine(Root, name)));
        Dialogs.Passwords.Enqueue(Password);
        await ViewModel.OpenPathAsync(Path.Combine(Root, name));
        Assert.Equal(["a.txt"], ViewModel.Items.Select(i => i.Name));
        AssertNoLeftovers();
    }
}