using PituZip.Engine;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.CommandLine;

/// <summary>
/// An archive as the app shows it: without an encryption around it, and with the files of a tar.gz instead of the one tar in it.
/// </summary>
internal sealed class OpenedArchive : IDisposable
{
    private static readonly string[] SingleFileFormats = ["gzip", "bzip2", "xz", "zstd", "lzma", "Z"];

    private readonly string _name;
    private readonly PasswordSource _passwords;
    private string? _temporary;

    private OpenedArchive(string path, PasswordSource passwords)
    {
        _name = Path.GetFileName(path);
        _passwords = passwords;
    }

    /// <summary>The archive with the files.</summary>
    public SevenZipArchive Archive { get; private set; } = null!;

    /// <summary>True if the file on the disk is the archive itself, and not something around it.</summary>
    public bool IsWhole => _temporary is null;

    /// <summary>Opens a file, and asks for a password if that is needed to see what is in it.</summary>
    public static OpenedArchive Open(SevenZipLibrary library, string path, IReadOnlyList<IArchiveEncryption> encryptions, PasswordSource passwords,
        CancellationToken cancellationToken)
    {
        var opened = new OpenedArchive(path, passwords);
        try
        {
            opened.Open(library, Path.GetFullPath(path), encryptions, cancellationToken);
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>Makes sure there is a password if one of the items needs it.</summary>
    public void Unlock(IEnumerable<ArchiveEntry> entries)
    {
        if (Archive.Password is null && entries.Any(e => e.IsEncrypted))
        {
            Archive.Password = _passwords.Get(_name);
        }
    }

    public void Dispose()
    {
        Archive?.Dispose();
        if (_temporary is not null)
        {
            Directory.Delete(_temporary, recursive: true);
        }
    }

    private void Open(SevenZipLibrary library, string path, IReadOnlyList<IArchiveEncryption> encryptions, CancellationToken cancellationToken)
    {
        if (File.Exists(path) && EncryptedFile.Find(path, encryptions) is { } encryption)
        {
            string plain = Path.Combine(CreateFolder(), Path.GetFileNameWithoutExtension(path));
            EncryptedFile.Decrypt(encryption, path, plain, _passwords.Get(_name), null, cancellationToken);
            path = plain;
        }

        try
        {
            Archive = library.Open(path, null, cancellationToken);
        }
        catch (ArchivePasswordException)
        {
            Archive = library.Open(path, _passwords.Get(_name), cancellationToken);
        }

        if (Archive.Entries is not [{ IsDirectory: false } entry] || !SingleFileFormats.Contains(Archive.Format.Name)
            || !entry.Path.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string folder = Directory.CreateDirectory(Path.Combine(CreateFolder(), "tar")).FullName;
        OperationSummary summary = Archive.Extract(folder, cancellationToken: cancellationToken);
        if (!summary.IsSuccess || Directory.GetFiles(folder) is not [var tar])
        {
            throw new SevenZipException(summary.Issues.Count > 0 ? summary.Issues[0].Describe() : Tr.Get("errors.items.unknown"));
        }

        Archive.Dispose();
        Archive = library.Open(tar, null, cancellationToken);
    }

    /// <summary>A folder that only this user can read.</summary>
    private string CreateFolder() => _temporary ??= Directory.CreateTempSubdirectory("pituzip-cli-").FullName;
}