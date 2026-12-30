using SevenZip.Plugins;

namespace SevenZip.Modules.Encryption;

/// <summary>The age file format (age-encryption.org/v1) with a password. The age tool can open these files too.</summary>
public sealed class AgeEncryption : IArchiveEncryption
{
    private readonly int? _workFactor;

    /// <summary>Creates it with the work factor that the age tool uses.</summary>
    public AgeEncryption()
    {
    }

    /// <summary>For tests, which cannot spend the usual time and memory on every file.</summary>
    internal AgeEncryption(int workFactor) => _workFactor = workFactor;

    /// <inheritdoc />
    public string Id => "age";

    /// <inheritdoc />
    public string Name => "age";

    /// <inheritdoc />
    public string Extension => "age";

    /// <inheritdoc />
    public int SignatureLength => Signature.Length;

    // The header of a password file: the version line, then the only stanza it may have. A file for public keys starts
    // with another stanza. The text form of age (armor) is not supported.
    private static ReadOnlySpan<byte> Signature => "age-encryption.org/v1\n-> scrypt "u8;

    /// <inheritdoc />
    public bool Recognizes(ReadOnlySpan<byte> start) => start.StartsWith(Signature);

    /// <inheritdoc />
    public string? CheckPassword(string password) => password.Length == 0 ? Tr.Get("errors.encryption.noPassword") : null;

    /// <inheritdoc />
    public void Encrypt(Stream input, Stream output, string password) => AgeLibrary.Encrypt(input, output, password, _workFactor);

    /// <inheritdoc />
    public void Decrypt(Stream input, Stream output, string password) => AgeLibrary.Decrypt(input, output, password);
}