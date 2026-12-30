using System.Security.Cryptography;
using System.Text;

using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Tests;

/// <summary>A fake encryption for tests only: a signature, a hash of the password and XOR. It protects nothing.</summary>
public sealed class FakeEncryption : IArchiveEncryption
{
    private static readonly byte[] Signature = "FAKEXOR1"u8.ToArray();

    /// <summary>Runs before encrypting, so that a test can fail or cancel there.</summary>
    public Action? BeforeEncrypt { get; set; }

    /// <inheritdoc/>
    public string Id => "fake.xor";

    /// <inheritdoc/>
    public string Name => "Fake";

    /// <inheritdoc/>
    public string Extension => "fake";

    /// <inheritdoc/>
    public int SignatureLength => Signature.Length;

    /// <inheritdoc/>
    public bool Recognizes(ReadOnlySpan<byte> start) => start.StartsWith(Signature);

    /// <inheritdoc/>
    public string? CheckPassword(string password) => password.Length < 4 ? "Use at least 4 characters." : null;

    /// <inheritdoc/>
    public void Encrypt(Stream input, Stream output, string password)
    {
        BeforeEncrypt?.Invoke();
        byte[] hash = Hash(password);
        output.Write(Signature);
        output.Write(hash);
        Xor(input, output, hash[0]);
    }

    /// <inheritdoc/>
    public void Decrypt(Stream input, Stream output, string password)
    {
        var header = new byte[Signature.Length + SHA256.HashSizeInBytes];
        if (input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length || !Recognizes(header))
        {
            throw new InvalidDataException("Not a fake encrypted file.");
        }

        byte[] hash = Hash(password);
        if (!header.AsSpan(Signature.Length).SequenceEqual(hash))
        {
            throw new ArchivePasswordException(wasProvided: true);
        }

        Xor(input, output, hash[0]);
    }

    private static byte[] Hash(string password) => SHA256.HashData(Encoding.UTF8.GetBytes(password));

    private static void Xor(Stream input, Stream output, byte key)
    {
        var buffer = new byte[4096];
        int read;
        while ((read = input.Read(buffer)) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                buffer[i] ^= key;
            }

            output.Write(buffer, 0, read);
        }
    }
}