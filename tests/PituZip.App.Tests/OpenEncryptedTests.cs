using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using PituZip.App.Models;
using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.App.ViewModels;
using PituZip.Engine;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>Opening archives that are encrypted as a whole, with a fake encryption.</summary>
public sealed class OpenEncryptedTests : AppTestBase
{
    private const string Outer = "outer-password";

    private readonly Xor _xor = new();
    private readonly ExtensionRegistry _extensions = ExtensionRegistry.CreateBuiltIn();
    private readonly MainWindowViewModel _app;

    public OpenEncryptedTests()
    {
        _extensions.Add(new Inline(c => c.AddEncryption(_xor)), "test", Root, PluginCapabilities.All);
        _app = new MainWindowViewModel(Dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()), Start, Settings, _extensions);
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _app.Dispose();
        base.Dispose();
    }

    private static byte[] Text(string value) => Encoding.UTF8.GetBytes(value);

    private string Encrypt(string source, string? name = null)
    {
        string target = Path.Combine(Root, name ?? Path.GetFileName(source) + ".fake");
        EncryptedFile.Encrypt(_xor, source, target, Outer, overwrite: false, null, CancellationToken.None);
        _xor.Decrypted.Clear();
        return target;
    }

    private string LockedZip(string name = "photos.zip") => Encrypt(CreateZip(name, ("a.txt", Text("a")), ("d/b.txt", Text("b"))));

    private string CreateTarGz(string name)
    {
        string path = Path.Combine(Root, name);
        using var gzip = new GZipStream(File.Create(path), CompressionLevel.Fastest);
        using var tar = new TarWriter(gzip);
        tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "src/main.c") { DataStream = new MemoryStream(Text("int main;")) });
        return path;
    }

    /// <summary>The app's temporary folder, found by where the fake wrote to.</summary>
    private string Temporary => Path.GetDirectoryName(Path.GetDirectoryName(_xor.Decrypted[0]))!;

    private string[] Leftovers() => Directory.Exists(Temporary) ? Directory.GetDirectories(Temporary) : [];

    private string Detail(string label) => Assert.Single(_app.Details.Rows, r => r.Label == label).Value;

    [Fact]
    public async Task Opens_it_as_the_encrypted_file_and_read_only()
    {
        string path = LockedZip();
        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(path);

        Assert.Equal([false, true], Dialogs.PasswordPrompts);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal(["d", "a.txt"], _app.Items.Select(i => i.Name));
        Assert.StartsWith("photos.zip.fake ", _app.Title);
        Assert.Equal("photos.zip.fake", Assert.Single(_app.Breadcrumbs).Name);
        Assert.Equal("photos.zip.fake", _app.Details.Name);
        Assert.Equal([path], Start.Recent.Select(r => r.Path));
        Assert.Equal("Encrypted (Fake)", Detail("Encryption"));
        Assert.Equal("Read-only", Detail("Editing"));
        Assert.Equal(Root, Detail("Location"));
        Assert.Contains($"{new FileInfo(path).Length}", Detail("Archive size").Replace(",", "").Replace(".", ""));
        Assert.Equal("photos.zip", Path.GetFileName(Assert.Single(_xor.Decrypted.Distinct(), File.Exists)));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Temporary));
        }

        Assert.False(_app.CanEdit);
        Assert.False(_app.AddFilesCommand.CanExecute(null));
        Assert.False(_app.UpCommand.CanExecute(null));
        Assert.Equal("Create a new archive", _app.DropActionText);
        _app.SelectedItems = [_app.Items[1]];
        Assert.False(_app.DeleteCommand.CanExecute(null));
        Assert.False(_app.RenameCommand.CanExecute(null));
        await _app.AddOrCompressAsync([Fixture("plain.7z")]);
        Assert.NotNull(Dialogs.SuggestedArchive);
        _app.SelectedItems = [];

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await _app.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Root, "photos"), Dialogs.SuggestedDestination);
        Assert.Equal(["a.txt", "d/b.txt"], OutputFiles());

        await _app.RevealCommand.ExecuteAsync(null);
        Assert.Equal([path], Dialogs.Revealed);
        await _app.CopyPathCommand.ExecuteAsync(null);
        Assert.Equal(path, Dialogs.Copied);
        await _app.ChecksumCommand.ExecuteAsync(null);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))), Dialogs.Checksums!.Text);
        Assert.Equal("photos.zip.fake", Dialogs.Checksums.FileName);

        await _app.CloseCommand.ExecuteAsync(null);
        Assert.Empty(Leftovers());
        Assert.True(File.Exists(path));
    }

    [Theory]
    [InlineData("photos.tar.gz", "photos.tar.gz.fake")]
    [InlineData("photos.tar.gz", "photos.tar.gz.FAKE")]
    public async Task Goes_straight_into_a_compressed_tar(string inner, string name)
    {
        string path = Encrypt(CreateTarGz(inner), name);
        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(path);

        Assert.Equal("src", Assert.Single(_app.Items).Name);
        Assert.Equal([name, "photos.tar"], _app.Breadcrumbs.Select(b => b.Name));
        Assert.Equal([path], Start.Recent.Select(r => r.Path));
        Assert.Equal("Encrypted (Fake)", Detail("Encryption"));
        Assert.Equal(path, Detail("Inside"));
        Assert.False(_app.CanEdit);

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await _app.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Root, "photos"), Dialogs.SuggestedDestination);
        Assert.Equal(["src/main.c"], OutputFiles());

        _app.UpCommand.Execute(null);
        Assert.False(_app.UpCommand.CanExecute(null));
        Assert.Equal(name, Assert.Single(_app.Breadcrumbs).Name);
        Assert.False(_app.CanEdit);
        Assert.Single(Leftovers());
        await _app.CloseCommand.ExecuteAsync(null);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task A_name_without_the_extension_is_kept()
    {
        string path = Encrypt(CreateZip("plain.zip", ("a.txt", Text("a"))), "secret");
        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(path);
        Assert.Equal("secret", Path.GetFileName(_xor.Decrypted[0]));

        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await _app.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Root, "secret extracted"), Dialogs.SuggestedDestination);
    }

    [Fact]
    public async Task The_copy_goes_when_another_archive_is_opened_or_the_app_closes()
    {
        string path = LockedZip();
        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(path);
        await _app.OpenPathAsync(Fixture("plain.7z"));
        Assert.Empty(Leftovers());
        Assert.False(_app.IsNested);
        Assert.Equal([Fixture("plain.7z"), path], Start.Recent.Select(r => r.Path));

        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(path);
        Assert.Single(Leftovers());
        _app.Dispose();
        Assert.False(Directory.Exists(Temporary));
    }

    [Fact]
    public async Task Cancelling_the_password_keeps_the_open_archive()
    {
        string open = LockedZip("first.zip");
        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(open);
        string status = _app.Status;

        string temporary = Temporary;

        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(null);
        await _app.OpenPathAsync(LockedZip());

        Assert.StartsWith("first.zip.fake", _app.Title);
        Assert.Equal(status, _app.Status);
        Assert.Equal([open], Start.Recent.Select(r => r.Path));
        Assert.Single(Directory.GetDirectories(temporary));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stopping_while_decrypting_leaves_nothing(bool closeApp)
    {
        string path = LockedZip();
        using var started = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        _xor.AfterDecrypt = () =>
        {
            started.Set();
            proceed.Wait(TimeSpan.FromSeconds(30));
        };
        Dialogs.Passwords.Enqueue(Outer);
        Task opening = _app.OpenPathAsync(path);
        Assert.True(started.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.True(File.Exists(_xor.Decrypted[0]));
        if (closeApp)
        {
            Task release = Task.Delay(200, TestContext.Current.CancellationToken).ContinueWith(_ => proceed.Set(), TaskScheduler.Default);
            _app.Dispose();

            // Dispose waited for the decryption, so nothing is left even before the rest has run.
            Assert.False(Directory.Exists(Temporary));
            await release;
        }
        else
        {
            _app.CancelCommand.Execute(null);
            proceed.Set();
        }

        await opening;
        Assert.False(_app.HasArchive);
        Assert.Empty(Start.Recent);
        Assert.Empty(Leftovers());
        Assert.Empty(Dialogs.Messages);
    }

    [Theory]
    [InlineData(typeof(InvalidDataException), "photos.zip.fake is damaged")]
    [InlineData(typeof(InvalidOperationException), "Fake: broken")]
    public async Task A_failing_decryption_keeps_the_open_archive(Type error, string message)
    {
        await _app.OpenPathAsync(Fixture("plain.7z"));
        string path = LockedZip();
        _xor.AfterDecrypt = () => throw (Exception)Activator.CreateInstance(error, "broken")!;
        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(path);

        Assert.Contains(message, Assert.Single(Dialogs.Messages));
        Assert.StartsWith("plain.7z", _app.Title);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task Content_that_is_not_an_archive_is_named_like_the_file_and_removed()
    {
        await _app.OpenPathAsync(Fixture("plain.7z"));
        string text = Path.Combine(Root, "notes.txt");
        File.WriteAllText(text, "just some text");
        string path = Encrypt(text);
        Dialogs.Passwords.Enqueue(Outer);
        await _app.OpenPathAsync(path);

        Assert.Equal($"'{path}' is not a supported archive, or it is damaged.", Assert.Single(Dialogs.Messages));
        Assert.StartsWith("plain.7z", _app.Title);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task An_encryption_that_fails_to_recognize_is_ignored()
    {
        var extensions = ExtensionRegistry.CreateBuiltIn();
        extensions.Add(new Inline(c =>
        {
            c.AddEncryption(new Xor { Id = "bad.one", Broken = true });
            c.AddEncryption(_xor);
        }), "bad", Root, PluginCapabilities.All, isBuiltIn: true);
        using var app = new MainWindowViewModel(Dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()), CreateStartPage(), Settings, extensions);

        await app.OpenPathAsync(Fixture("plain.7z"));
        Assert.True(app.HasArchive);
        Dialogs.Passwords.Enqueue(Outer);
        await app.OpenPathAsync(LockedZip());
        Assert.StartsWith("photos.zip.fake", app.Title);
        Assert.Empty(Dialogs.Messages);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_archive_inside_with_a_password_is_asked_separately(bool enter)
    {
        string inner = Path.Combine(Root, "names.7z");
        File.Copy(Fixture("encrypted-names.7z"), inner);
        string path = Encrypt(inner);
        Dialogs.Passwords.Enqueue(Outer);
        Dialogs.Passwords.Enqueue(enter ? Password : null);
        await _app.OpenPathAsync(path);

        Assert.Equal([false, false], Dialogs.PasswordPrompts);
        Assert.Equal(enter, _app.HasArchive);
        Assert.Equal(enter ? 1 : 0, Leftovers().Length);
        Assert.Empty(Dialogs.Messages);
    }

    /// <summary>box.zip with an encrypted file in it, opened by double-click.</summary>
    private async Task OpenFromInsideAsync(string encrypted, params string?[] passwords)
    {
        await _app.OpenPathAsync(CreateZip("box.zip", (Path.GetFileName(encrypted), File.ReadAllBytes(encrypted))));
        foreach (string? password in passwords)
        {
            Dialogs.Passwords.Enqueue(password);
        }

        await _app.OpenItemCommand.ExecuteAsync(_app.Items[0]);
    }

    [Fact]
    public async Task Opens_an_encrypted_archive_inside_an_archive()
    {
        await OpenFromInsideAsync(LockedZip(), Outer);

        Assert.Equal(["box.zip", "photos.zip.fake"], _app.Breadcrumbs.Select(b => b.Name));
        Assert.Equal("Encrypted (Fake)", Detail("Encryption"));
        Assert.EndsWith("box.zip", Detail("Inside"));
        Assert.False(_app.CanEdit);
        Assert.Empty(Dialogs.OpenedFiles);
        Assert.Equal([Path.Combine(Root, "box.zip")], Start.Recent.Select(r => r.Path));

        // Only the decrypted copy is kept, not also the file it came from.
        Assert.Single(Leftovers());
        _app.UpCommand.Execute(null);
        Assert.Empty(Leftovers());
        Assert.True(_app.CanEdit);
        Assert.DoesNotContain(_app.Details.Rows, r => r.Value.Contains("Fake", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_open_from_inside_leaves_nothing(bool notAnArchive)
    {
        string source = Path.Combine(Root, "notes.zip");
        File.WriteAllText(source, "just some text");
        await OpenFromInsideAsync(Encrypt(source), notAnArchive ? Outer : null);

        Assert.Equal("box.zip", Assert.Single(_app.Breadcrumbs).Name);
        Assert.Equal(notAnArchive ? 1 : 0, Dialogs.Messages.Count);
        if (notAnArchive)
        {
            Assert.StartsWith("'notes.zip.fake' is not", Dialogs.Messages[0]);
            Assert.Empty(Leftovers());
        }
    }

    [Fact]
    public async Task The_start_page_marks_encrypted_files_as_archives()
    {
        File.WriteAllText(Path.Combine(Home, "a.fake"), "x");
        File.WriteAllText(Path.Combine(Home, "b.txt"), "x");
        await Start.RefreshAsync();

        Assert.Equal([true, false], Start.Items.Select(i => i.IsArchive));
        Assert.True(DiskItem.HasArchiveExtension("x.tar.gz.fake", ["fake"]));
        Assert.False(DiskItem.HasArchiveExtension("x.fake"));
    }

    /// <summary>Signature, hash of the password, and the content XORed. Good for tests only.</summary>
    private sealed class Xor : IArchiveEncryption
    {
        private static readonly byte[] Signature = "XORTEST"u8.ToArray();

        public string Id { get; init; } = "test.xor";

        public string Name => "Fake";

        public string Extension => "fake";

        public int SignatureLength => Signature.Length;

        public bool Broken { get; init; }

        /// <summary>The files that were decrypted to.</summary>
        public List<string> Decrypted { get; } = [];

        public Action? AfterDecrypt { get; set; }

        public bool Recognizes(ReadOnlySpan<byte> start) =>
            Broken ? throw new InvalidOperationException("broken") : start.SequenceEqual(Signature);

        public void Encrypt(Stream input, Stream output, string password)
        {
            output.Write(Signature);
            output.Write(SHA256.HashData(Text(password)));
            Transform(input, output);
        }

        public void Decrypt(Stream input, Stream output, string password)
        {
            var header = new byte[Signature.Length + SHA256.HashSizeInBytes];
            input.ReadExactly(header);
            if (!header.AsSpan(Signature.Length).SequenceEqual(SHA256.HashData(Text(password))))
            {
                throw new ArchivePasswordException(wasProvided: true);
            }

            Transform(input, output);
            if (output is FileStream file)
            {
                Decrypted.Add(file.Name);
                file.Flush();
            }

            AfterDecrypt?.Invoke();
        }

        private static void Transform(Stream input, Stream output)
        {
            var buffer = new byte[4096];
            int read;
            while ((read = input.Read(buffer)) > 0)
            {
                for (int i = 0; i < read; i++)
                {
                    buffer[i] ^= 0x5A;
                }

                output.Write(buffer, 0, read);
            }
        }
    }

    private sealed class Inline(Action<IPluginContext> initialize) : IPituZipPlugin
    {
        public void Initialize(IPluginContext context) => initialize(context);
    }
}