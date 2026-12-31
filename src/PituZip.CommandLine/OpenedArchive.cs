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

    private readonly PasswordSource _passwords;
    private readonly bool _largeMemory;
    private string _name;
    private TemporaryFolder? _temporary;

    private OpenedArchive(string path, PasswordSource passwords, bool largeMemory)
    {
        Files = [path];
        _name = Path.GetFileName(path);
        _passwords = passwords;
        _largeMemory = largeMemory;
    }

    /// <summary>The archive with the files.</summary>
    public SevenZipArchive Archive { get; private set; } = null!;

    /// <summary>The files on the disk, several for an archive in parts.</summary>
    public IReadOnlyList<string> Files { get; private set; }

    /// <summary>True if the file on the disk is the archive itself, and not something around it.</summary>
    public bool IsWhole => _temporary is null;

    /// <summary>True if the archive, or anything around it, has a password.</summary>
    public bool IsProtected { get => field || Archive.IsEncrypted; private set; }

    /// <summary>Opens a file, and asks for a password if that is needed to see what is in it.</summary>
    public static OpenedArchive Open(SevenZipLibrary library, string path, IReadOnlyList<IArchiveEncryption> encryptions, PasswordSource passwords,
        bool largeMemory, CancellationToken cancellationToken)
    {
        var opened = new OpenedArchive(Path.GetFullPath(path), passwords, largeMemory);
        try
        {
            opened.Open(library, encryptions, cancellationToken);
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>Makes sure that items can be unpacked: there is a password if one of them needs it, and they do not need too much memory.</summary>
    /// <exception cref="SevenZipException">They need more memory than the user allowed.</exception>
    public void Prepare(IReadOnlyCollection<ArchiveEntry> entries)
    {
        long needed = MemoryEstimate.ToExtract(entries);
        if (needed > MemoryEstimate.DefaultLimit && !_largeMemory)
        {
            throw new SevenZipException($"This needs {needed >> 20} MB of memory. If you trust the archive, add --large-memory.");
        }

        if (Archive.Password is null && entries.Any(e => e.IsEncrypted))
        {
            Archive.Password = _passwords.Get(_name);
        }
    }

    public void Dispose()
    {
        Archive?.Dispose();
        _temporary?.Dispose();
    }

    private void Open(SevenZipLibrary library, IReadOnlyList<IArchiveEncryption> encryptions, CancellationToken cancellationToken)
    {
        string path = Files[0];
        if (File.Exists(path) && EncryptedFile.Find(path, encryptions) is { } encryption)
        {
            string plain = Path.Combine(CreateFolder(), Path.GetFileNameWithoutExtension(path));
            EncryptedFile.Decrypt(encryption, path, plain, _passwords.Get(_name), null, cancellationToken);
            IsProtected = true;
            path = plain;
            _name = Path.GetFileName(plain);
        }

        try
        {
            Archive = library.Open(path, null, cancellationToken);
        }
        catch (ArchivePasswordException)
        {
            Archive = library.Open(path, _passwords.Get(_name), cancellationToken);
        }

        if (IsWhole)
        {
            Files = Archive.FilePaths;
        }

        if (Archive.Entries is not [{ IsDirectory: false } entry] || !SingleFileFormats.Contains(Archive.Format.Name)
            || !entry.Path.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Prepare(Archive.Entries);
        string folder = CreateFolder();
        OperationSummary summary = Archive.Extract(folder, cancellationToken: cancellationToken);
        if (!summary.IsSuccess || Directory.GetFiles(folder) is not [var tar])
        {
            throw new SevenZipException(summary.Issues.Count > 0 ? summary.Issues[0].Describe() : Tr.Get("errors.items.unknown"));
        }

        Archive.Dispose();
        Archive = library.Open(tar, null, cancellationToken);
    }

    /// <summary>A folder that only this user can read. If this program is killed, the next start of PituZip deletes it.</summary>
    private string CreateFolder() => (_temporary ??= new TemporaryFolder()).CreateSubfolder();
}