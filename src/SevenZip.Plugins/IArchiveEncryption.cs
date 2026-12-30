using SevenZip.Engine;

namespace SevenZip.Plugins;

/// <summary>
/// Encrypts a finished archive as a whole, so it works with every format. The result is another file around the archive,
/// such as photos.tar.gz.age.
/// </summary>
/// <remarks>
/// Use an established file format and library. The app decides where files go, shows progress, handles cancelling and removes
/// what is left after an error; an implementation only turns one stream into the other. It is called off the UI thread, and
/// may be called for several files at the same time.
/// </remarks>
public interface IArchiveEncryption
{
    /// <summary>Stable id.</summary>
    string Id { get; }

    /// <summary>Name for display, such as "age".</summary>
    string Name { get; }

    /// <summary>File extension without the dot. It is added to that of the archive.</summary>
    string Extension { get; }

    /// <summary>How many bytes <see cref="Recognizes"/> needs to see.</summary>
    int SignatureLength { get; }

    /// <summary>True if a file with this start is encrypted this way with a password.</summary>
    /// <param name="start">The first <see cref="SignatureLength"/> bytes, or fewer if the file is shorter.</param>
    bool Recognizes(ReadOnlySpan<byte> start);

    /// <summary>Explains why a password cannot be used, or returns null if it can.</summary>
    string? CheckPassword(string password) => null;

    /// <summary>Encrypts everything that is left in <paramref name="input"/>. Leaves both streams open.</summary>
    void Encrypt(Stream input, Stream output, string password);

    /// <summary>Decrypts everything that is left in <paramref name="input"/>. Leaves both streams open.</summary>
    /// <exception cref="ArchivePasswordException">The password is wrong.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or not supported.</exception>
    void Decrypt(Stream input, Stream output, string password);
}