using System.IO.Compression;
using System.Security.Cryptography;

using SevenZip.App.Plugins;
using SevenZip.App.Services;
using SevenZip.Engine;
using SevenZip.Modules.Encryption;
using SevenZip.Plugins;

namespace SevenZip.App.Tests;

/// <summary>The age encryption of the built-in module, run the way the app runs it.</summary>
public sealed class AgeEncryptionTests : AppTestBase
{
    private const int Chunk = 64 * 1024;

    // Low, so that the tests stay quick.
    private readonly AgeEncryption _age = new(workFactor: 10);

    private string Source => Path.Combine(Root, "a.zip");

    private string Encrypted => Path.Combine(Root, "a.zip.age");

    private string Target => Path.Combine(Root, "out.zip");

    [Fact]
    public void The_module_is_registered()
    {
        IArchiveEncryption age = Assert.Single(ExtensionRegistry.CreateBuiltIn().Encryptions);
        Assert.Equal(("age", "age", "age"), (age.Id, age.Name, age.Extension));
        Assert.NotNull(age.CheckPassword(string.Empty));
        Assert.Null(age.CheckPassword("x"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData((3 * Chunk) + 7)]
    [InlineData(2 * Chunk)]
    public void Files_come_back_as_they_were(int length)
    {
        byte[] data = Encrypt(length);
        Assert.Same(_age, EncryptedFile.Find(Encrypted, [_age]));

        Decrypt();
        Assert.Equal(data, File.ReadAllBytes(Target));
    }

    [Fact]
    public void The_usual_work_factor_works()
    {
        var age = new AgeEncryption();
        File.WriteAllText(Source, "hello");
        EncryptedFile.Encrypt(age, Source, Encrypted, Password, overwrite: false, null, CancellationToken.None);
        EncryptedFile.Decrypt(age, Encrypted, Target, Password, null, CancellationToken.None);
        Assert.Equal("hello", File.ReadAllText(Target));
    }

    [Fact]
    public void Files_of_the_original_javascript_package_open()
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "age-js.zip.age");
        Assert.Same(_age, EncryptedFile.Find(fixture, [_age]));

        EncryptedFile.Decrypt(_age, fixture, Target, Password, null, CancellationToken.None);
        using ZipArchive zip = ZipFile.OpenRead(Target);
        using var reader = new StreamReader(Assert.Single(zip.Entries).Open());
        Assert.Equal("hello from age", reader.ReadToEnd());
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("")]
    public void A_wrong_password_leaves_nothing(string password)
    {
        Encrypt(100);
        var error = Assert.Throws<ArchivePasswordException>(() => Decrypt(password));
        Assert.True(error.WasProvided);
        Assert.False(File.Exists(Target));
    }

    [Fact]
    public void Damaged_files_leave_nothing()
    {
        Encrypt((2 * Chunk) + 100);
        byte[] good = File.ReadAllBytes(Encrypted);
        int header = good.AsSpan().IndexOf("\n--- "u8) + 1;
        int payload = header + good.AsSpan(header).IndexOf((byte)'\n') + 1;

        // Cut in the header, after it, after the nonce, at the end of a chunk and just before the end.
        int[] cuts = [10, header, payload, payload + 16, payload + 16 + Chunk + 16, good.Length - 1];
        // The version, the salt, the wrapped key, the header's MAC, the nonce, two chunks and the last byte.
        int[] flips = [3, 34, header - 10, header + 8, payload + 1, payload + 20, payload + Chunk + 100, good.Length - 1];

        IEnumerable<byte[]> damaged = cuts.Select(length => good[..length])
            .Concat(flips.Select(at =>
            {
                byte[] copy = [.. good];
                copy[at] ^= 1;
                return copy;
            }))
            .Append([.. good, 0]);
        foreach (byte[] bytes in damaged)
        {
            File.WriteAllBytes(Encrypted, bytes);
            Assert.ThrowsAny<SevenZipException>(() => Decrypt());
            Assert.False(File.Exists(Target));
        }
    }

    [Fact]
    public void Cancelling_leaves_nothing()
    {
        File.WriteAllBytes(Source, RandomNumberGenerator.GetBytes(4 * Chunk));
        using var encrypting = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => EncryptedFile.Encrypt(_age, Source, Encrypted, Password, overwrite: false,
            new CancelHalfway(encrypting), encrypting.Token));
        Assert.Equal([Source], Directory.GetFiles(Root, "*", SearchOption.TopDirectoryOnly));

        EncryptedFile.Encrypt(_age, Source, Encrypted, Password, overwrite: false, null, CancellationToken.None);
        using var decrypting = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => EncryptedFile.Decrypt(_age, Encrypted, Target, Password,
            new CancelHalfway(decrypting), decrypting.Token));
        Assert.False(File.Exists(Target));
    }

    [Fact]
    public void Errors_of_the_streams_come_through_unchanged()
    {
        Encrypt(100);
        using var broken = new BrokenStream();
        using FileStream encrypted = File.OpenRead(Encrypted);
        using var plain = new MemoryStream(new byte[100]);
        Assert.Same(broken.Error, Assert.Throws<IOException>(() => _age.Encrypt(broken, new MemoryStream(), Password)));
        Assert.Same(broken.Error, Assert.Throws<IOException>(() => _age.Encrypt(plain, broken, Password)));
        Assert.Same(broken.Error, Assert.Throws<IOException>(() => _age.Decrypt(broken, new MemoryStream(), Password)));
        Assert.Same(broken.Error, Assert.Throws<IOException>(() => _age.Decrypt(encrypted, broken, Password)));
    }

    [Fact]
    public void Files_for_public_keys_and_other_files_are_not_recognized()
    {
        File.WriteAllText(Encrypted, "age-encryption.org/v1\n-> X25519 TEiF0ypqr+bpvcqXNyCVJpL7OuwPdVwPL7KQEbFDOCc\n");
        Assert.Null(EncryptedFile.Find(Encrypted, [_age]));
        File.WriteAllText(Encrypted, "age-encryption.org/v1\n");
        Assert.Null(EncryptedFile.Find(Encrypted, [_age]));
    }

    [Fact]
    public void An_existing_file_is_kept()
    {
        File.WriteAllText(Source, "new");
        File.WriteAllText(Encrypted, "old");
        Assert.Throws<IOException>(() => EncryptedFile.Encrypt(_age, Source, Encrypted, Password, overwrite: false, null,
            CancellationToken.None));
        Assert.Equal("old", File.ReadAllText(Encrypted));
        Assert.Equal(2, Directory.GetFiles(Root).Length);
    }

    private byte[] Encrypt(int length)
    {
        byte[] data = RandomNumberGenerator.GetBytes(length);
        File.WriteAllBytes(Source, data);
        EncryptedFile.Encrypt(_age, Source, Encrypted, Password, overwrite: false, null, CancellationToken.None);
        return data;
    }

    private void Decrypt(string password = Password) =>
        EncryptedFile.Decrypt(_age, Encrypted, Target, password, null, CancellationToken.None);

    private sealed class CancelHalfway(CancellationTokenSource source) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value)
        {
            if (value.Completed >= value.Total / 2)
            {
                source.Cancel();
            }
        }
    }

    /// <summary>Fails every read and write, like a disk that was unplugged.</summary>
    private sealed class BrokenStream : MemoryStream
    {
        public IOException Error { get; } = new("Unplugged.");

        public override int Read(byte[] buffer, int offset, int count) => throw Error;

        public override int Read(Span<byte> buffer) => throw Error;

        public override int ReadByte() => throw Error;

        public override void Write(byte[] buffer, int offset, int count) => throw Error;

        public override void Write(ReadOnlySpan<byte> buffer) => throw Error;

        public override void WriteByte(byte value) => throw Error;
    }
}