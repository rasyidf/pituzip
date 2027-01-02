using PituZip.Engine;
using PituZip.Links;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.CommandLine;

/// <summary>
/// An archive as the app shows it: without an encryption around it, and with the files of a tar.gz instead of the one tar in it.
/// </summary>
internal sealed class OpenedArchive : IDisposable
{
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

    /// <summary>File name of the archive that was opened. For one from a link, the server can say it.</summary>
    public string Name => Path.GetFileName(Files[0]);

    /// <summary>The files on the disk, several for an archive in parts.</summary>
    public IReadOnlyList<string> Files { get; private set; }

    /// <summary>True if the file on the disk is the archive itself, and not something around it.</summary>
    public bool IsWhole => _temporary is null;

    /// <summary>True if the archive, or anything around it, has a password.</summary>
    public bool IsProtected { get => field || Archive.IsEncrypted; private set; }

    /// <summary>True if there was damage around a tar archive, as in a tar.gz. Any file in it can be wrong then, and nothing shows which.</summary>
    public bool MayBeWrong { get; private set; }

    /// <summary>Opens a file, and asks for a password if that is needed to see what is in it.</summary>
    /// <param name="library">The engine.</param>
    /// <param name="path">The file.</param>
    /// <param name="encryptions">What can be around it.</param>
    /// <param name="passwords">Gives the password.</param>
    /// <param name="largeMemory">True to allow any amount of memory.</param>
    /// <param name="isRescue">True to go on with what is left of a damaged tar.gz.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    public static OpenedArchive Open(SevenZipLibrary library, string path, IReadOnlyList<IArchiveEncryption> encryptions, PasswordSource passwords,
        bool largeMemory, bool isRescue, CancellationToken cancellationToken)
    {
        var opened = new OpenedArchive(Path.GetFullPath(path), passwords, largeMemory);
        try
        {
            opened.Open(library, encryptions, isRescue, cancellationToken);
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>Opens an archive from a link. It is read from the server, or fetched first if that is not possible.</summary>
    /// <param name="library">The engine.</param>
    /// <param name="source">The file on the server.</param>
    /// <param name="encryptions">What can be around it.</param>
    /// <param name="passwords">Gives the password.</param>
    /// <param name="largeMemory">True to allow any amount of memory.</param>
    /// <param name="download">Fetches all of it into a file.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    public static OpenedArchive Open(SevenZipLibrary library, LinkSource source, IReadOnlyList<IArchiveEncryption> encryptions, PasswordSource passwords,
        bool largeMemory, Action<LinkSource, string> download, CancellationToken cancellationToken)
    {
        var opened = new OpenedArchive(source.Name, passwords, largeMemory);
        HttpRangeStream? stream = null;
        try
        {
            stream = source.HasRanges ? source.OpenStream() : null;
            if (stream is null || IsEncrypted(stream, encryptions, cancellationToken))
            {
                // What is around an archive can only be taken off a file.
                string file = Path.Combine(opened.CreateFolder(), source.Name);
                download(source, file);
                opened.Files = [file];
                opened.Open(library, encryptions, isRescue: false, cancellationToken);
                return opened;
            }

            opened.OpenArchive(password => library.Open(stream, source.Name, isDownloaded: true, password, cancellationToken));
            stream = null;
            opened.OpenTar(library, isRescue: false, cancellationToken);
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
        finally
        {
            stream?.Dispose();
        }
    }

    private static bool IsEncrypted(HttpRangeStream stream, IReadOnlyList<IArchiveEncryption> encryptions, CancellationToken cancellationToken)
    {
        stream.CancellationToken = cancellationToken;
        return EncryptedFile.Find(stream, encryptions) is not null;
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

    private void Open(SevenZipLibrary library, IReadOnlyList<IArchiveEncryption> encryptions, bool isRescue, CancellationToken cancellationToken)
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

        OpenArchive(password => library.Open(path, password, cancellationToken));
        if (IsWhole)
        {
            Files = Archive.FilePaths;
        }

        OpenTar(library, isRescue, cancellationToken);
    }

    private void OpenArchive(Func<string?, SevenZipArchive> open)
    {
        try
        {
            Archive = open(null);
        }
        catch (ArchivePasswordException)
        {
            Archive = open(_passwords.Get(_name));
        }
    }

    /// <summary>Goes on to the tar in a tar.gz and the like.</summary>
    private void OpenTar(SevenZipLibrary library, bool isRescue, CancellationToken cancellationToken)
    {
        if (Archive.TarInside is not { } entry)
        {
            return;
        }

        Prepare(Archive.Entries);
        string folder = CreateFolder();
        if (isRescue)
        {
            string rest = Path.Combine(folder, "rest.tar");
            MayBeWrong = !Archive.ExtractRest(entry, rest, cancellationToken: cancellationToken);
            Archive.Dispose();
            try
            {
                Archive = library.Open(rest, null, cancellationToken);
            }
            catch (UnsupportedArchiveException)
            {
                throw new SevenZipException(Tr.Get("errors.rescue.nothing"));
            }

            return;
        }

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