using System.Globalization;
using System.Reflection;
using System.Text;

using PituZip.Engine;
using PituZip.Links;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.CommandLine;

/// <summary>PituZip without a window: lists, tests, extracts, creates, changes and converts archives.</summary>
/// <remarks>The texts are always in English, so that scripts get the same on every computer.</remarks>
/// <param name="output">Gets the results.</param>
/// <param name="error">Gets problems and progress.</param>
/// <param name="passwords">Where passwords come from.</param>
/// <param name="isTerminal">True if a person reads the output, and not another program.</param>
public sealed class CommandLineApp(TextWriter output, TextWriter error, PasswordSource passwords, bool isTerminal)
{
    /// <summary>Exit code if everything went well.</summary>
    public const int Succeeded = 0;

    /// <summary>Exit code if the work is done, but not for everything.</summary>
    public const int Incomplete = 1;

    /// <summary>Exit code if nothing could be done, also for a wrong command.</summary>
    public const int Failed = 2;

    /// <summary>Exit code after Ctrl+C, as in other programs.</summary>
    public const int Cancelled = 130;

    private const string Help = """
        Usage: pituzip <command> [options] <names>

          list <archive>                Show what is in an archive
          test <archives>               Check that archives are not damaged
          extract <archives>            Extract archives
          inspect <file>                Show what is known about a self-extracting file, without starting it
          search <archive> <text>       List the files in an archive that contain a text
          create <archive> <files>      Create an archive. Its name says the format, such as a.7z or a.tar.gz
          add <archive> <files>         Add files to a 7z, zip or tar archive, or replace them
          delete <archive> <patterns>   Delete files and folders from a 7z, zip or tar archive
          convert <archive> <new name>  Write an archive again in the format that the new name says. The old one stays
          rescue <archive> <new name>   Save the whole files of a damaged archive to a new one. The old one stays
          help, --version

        list
          --names                Only the paths, one in each line

        extract
          -o, --output <folder>  Where to. Without it, the current folder
          --own-folder           A folder for each archive, with its name
          --only <pattern>       Only what fits, such as "*.jpg", docs or "docs/*.md". Can be given several times
          --overwrite            Replace files that exist. Without it, they stay and are listed
          --rename               Keep both, with a number in the name of the new file

        search
          --case                 Capital and small letters are different
          --only <pattern>       Only look in what fits, as for extract

        create, convert, rescue
          -p, --password         Protect the new archive, with AES-256. For other formats than 7z and zip,
                                 add .age to the name, such as a.tar.gz.age
          --hide-names           Also hide the names of the files. Only for 7z
          --no-password          convert, rescue: allow that the new archive has no password although the old one has
          --level <level>        store, fastest, fast, normal, maximum or ultra. Also for add
          --overwrite            Replace an archive that exists

        add
          --newer                Only files that are new, or newer than those in the archive

        delete
          --dry-run              Only show what would be deleted
          A pattern is as for --only, but small and capital letters are different.

        All commands
          -q, --quiet            Only show problems
          --large-memory         Allow archives that need more than 4 GB, or half of the memory
          --                     Everything after it is a name

        For list, test, extract, inspect and search, an archive can also be a link that starts with https:// or http://.
        Only what is needed is fetched, if the server can send parts.

        PituZip asks for passwords in the terminal, or takes them from the variable PITUZIP_PASSWORD. A new archive
        gets the one in PITUZIP_NEW_PASSWORD, if there is one.
        The exit code is 0 if all went well, 1 if something was left out or is damaged, and 2 if it failed.
        Any other file or option opens the window.
        """;

    private static readonly string[] Common = ["--quiet", "--large-memory"];

    private readonly Lazy<SevenZipLibrary> _library = new(() => SevenZipLibrary.Load());
    private readonly OutputFormats _formats = new();

    /// <summary>True if the arguments are for this, and not for the window.</summary>
    /// <param name="arguments">The arguments of the program.</param>
    public static bool IsCommand(IReadOnlyList<string> arguments) =>
        arguments.Count > 0 && arguments[0] is "list" or "test" or "extract" or "inspect" or "search" or "create" or "add" or "delete" or "convert" or "rescue" or "help" or "--help" or "-h" or "--version";

    /// <summary>Runs a command in the terminal that the program was started from, until it is done or Ctrl+C stops it.</summary>
    /// <param name="arguments">The arguments of the program.</param>
    /// <returns>The exit code.</returns>
    public static int RunInTerminal(IReadOnlyList<string> arguments)
    {
        LocalizationService.Current.Use("en-US");
        if (OperatingSystem.IsWindows())
        {
            try
            {
                // The old code pages have no place for most names.
                Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            }
            catch (IOException)
            {
                // There is no terminal.
            }
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            // Leaves time to remove what is not complete.
            e.Cancel = true;
            stop.Cancel();
        };
        return new CommandLineApp(Console.Out, Console.Error, PasswordSource.Terminal, !Console.IsOutputRedirected).Run(arguments, stop.Token);
    }

    /// <summary>How long to wait for servers.</summary>
    internal LinkOptions LinkOptions { get; init; } = new();

    /// <summary>Runs a command.</summary>
    /// <param name="arguments">The command, its options and names.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>The exit code.</returns>
    public int Run(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        try
        {
            string[] rest = [.. arguments.Skip(1)];
            if (rest.TakeWhile(r => r != "--").Any(r => r is "--help" or "-h"))
            {
                return ShowHelp();
            }

            if (arguments[0] is "create" or "add" or "delete" or "convert" or "rescue")
            {
                CheckNoLinks(rest);
            }

            return arguments[0] switch
            {
                "list" => List(new Arguments(rest, ["--names", .. Common], []), cancellationToken),
                "test" => Test(new Arguments(rest, Common, []), cancellationToken),
                "extract" => Extract(new Arguments(rest, ["--own-folder", "--overwrite", "--rename", .. Common], ["--output", "--only"]), cancellationToken),
                "inspect" => Inspect(new Arguments(rest, Common, []), cancellationToken),
                "search" => Search(new Arguments(rest, ["--case", .. Common], ["--only"]), cancellationToken),
                "create" => Create(new Arguments(rest, ["--password", "--hide-names", "--overwrite", .. Common], ["--level"]), cancellationToken),
                "add" => Add(new Arguments(rest, ["--newer", .. Common], ["--level"]), cancellationToken),
                "delete" => Delete(new Arguments(rest, ["--dry-run", .. Common], []), cancellationToken),
                "convert" => Convert(new Arguments(rest, ["--password", "--hide-names", "--no-password", "--overwrite", .. Common], ["--level"]), cancellationToken),
                "rescue" => Rescue(new Arguments(rest, ["--password", "--hide-names", "--no-password", "--overwrite", .. Common], ["--level"]), cancellationToken),
                "--version" => ShowVersion(),
                _ => ShowHelp(),
            };
        }
        catch (OperationCanceledException)
        {
            error.WriteLine("Stopped.");
            return Cancelled;
        }
        catch (UsageException e)
        {
            error.WriteLine($"pituzip: {Clean(e.Message)}");
            error.WriteLine("Run \"pituzip help\" for all commands.");
            return Failed;
        }
        catch (Exception e) when (e is SevenZipException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"pituzip: {Clean(e.Message)}");
            return Failed;
        }
    }

    private int ShowHelp()
    {
        output.WriteLine(Help);
        return Succeeded;
    }

    private int ShowVersion()
    {
        string version = typeof(CommandLineApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        output.WriteLine($"PituZip {version.Split('+')[0]}");
        return Succeeded;
    }

    private int List(Arguments arguments, CancellationToken cancellationToken)
    {
        using OpenedArchive opened = Open(Single(arguments), arguments, cancellationToken);
        bool onlyNames = arguments.Has("--names");
        foreach (ArchiveEntry entry in opened.Archive.Entries)
        {
            string path = PathOf(entry) + (entry.IsDirectory ? "/" : "");
            string time = entry.ModifiedUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "";
            output.WriteLine(onlyNames ? Show(path)
                : string.Create(CultureInfo.InvariantCulture, $"{time,-16}  {(entry.IsDirectory ? null : entry.Size),14}  {Show(path)}"));
        }

        return CheckHeaders(opened.Archive, arguments.Names[0]);
    }

    private int Test(Arguments arguments, CancellationToken cancellationToken) => ForEachArchive(arguments, path =>
    {
        using OpenedArchive opened = Open(path, arguments, cancellationToken);
        opened.Prepare(opened.Archive.Entries);
        OperationSummary summary = WithProgress(arguments, p => opened.Archive.Test(null, p, cancellationToken));
        int code = Math.Max(Report(summary.Issues), CheckHeaders(opened.Archive, path));
        Say(arguments, $"{Clean(path)}: {(code == Succeeded ? "no problems" : "has problems")}");
        return code;
    });

    private int Extract(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Has("--overwrite") && arguments.Has("--rename"))
        {
            throw new UsageException("--overwrite and --rename exclude each other.");
        }

        var filter = new NameFilter(arguments.Values("--only").Select(Pattern), []);
        string output = arguments.Value("--output") ?? Environment.CurrentDirectory;
        bool ownFolder = arguments.Has("--own-folder");
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return ForEachArchive(arguments, path =>
        {
            using OpenedArchive opened = Open(path, arguments, cancellationToken);
            ArchiveEntry[] entries = [.. opened.Archive.Entries.Where(filter.Matches)];
            if (entries.Length == 0 && !filter.IsEmpty)
            {
                throw new SevenZipException("Nothing in the archive fits.");
            }

            opened.Prepare(entries);
            var options = new ExtractOptions
            {
                Overwrite = arguments.Has("--overwrite") ? OverwriteMode.Overwrite : arguments.Has("--rename") ? OverwriteMode.Rename : OverwriteMode.Skip,
                AvoidDuplicateRoot = ownFolder,
            };
            string target = ownFolder ? Unused(Path.Combine(output, _formats.FolderNameFor(opened.Name)), folders) : output;
            OperationSummary summary = WithProgress(arguments, p => opened.Archive.Extract(target, options, entries, p, cancellationToken));
            Say(arguments, $"{Clean(path)}: extracted {Count(summary.SucceededCount)}");
            return Math.Max(Report(summary.Issues), CheckHeaders(opened.Archive, path));
        });
    }

    private int Inspect(Arguments arguments, CancellationToken cancellationToken)
    {
        using OpenedArchive opened = Open(Single(arguments), arguments, cancellationToken);
        if (opened.Archive.InspectProgram(cancellationToken) is not { } facts)
        {
            throw new SevenZipException("This is not a self-extracting file.");
        }

        output.WriteLine($"Program    {ProgramText.OfProgram(facts)}");
        if (ProgramText.OfDataBetween(facts) is { } between)
        {
            output.WriteLine($"Between    {between}");
        }

        foreach (string line in (facts.Instructions ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            output.WriteLine($"           {Clean(line)}");
        }

        output.WriteLine($"Publisher  {Clean(ProgramText.OfSignature(facts))}");
        output.WriteLine($"Archive    {opened.Archive.Format.Name}, not tested");
        output.WriteLine(Tr.Get("program.noScan"));
        return facts.Signature == SignatureState.Broken ? Incomplete : CheckHeaders(opened.Archive, arguments.Names[0]);
    }

    private int Search(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Names is not [var path, { Length: > 0 } text])
        {
            throw new UsageException("Name the archive, then the text. Put a text with spaces in quotes.");
        }

        using OpenedArchive opened = Open(path, arguments, cancellationToken);
        var filter = new NameFilter(arguments.Values("--only").Select(Pattern), []);
        ArchiveEntry[] entries = [.. opened.Archive.Entries.Where(e => !e.IsDirectory && filter.Matches(e))];
        if (entries.Length == 0 && !filter.IsEmpty)
        {
            throw new SevenZipException("Nothing in the archive fits.");
        }

        opened.Prepare(entries);
        TextSearchResult result = WithProgress(arguments, p => TextSearch.Run(opened.Archive, entries, text, arguments.Has("--case"), p, cancellationToken));
        foreach (ArchiveEntry entry in result.Found)
        {
            output.WriteLine(Show(PathOf(entry)));
        }

        if (result.NotText > 0 && !arguments.Has("--quiet"))
        {
            // Not with the results, so that other programs get only paths.
            error.WriteLine($"Left out {Count(result.NotText)} without text.");
        }

        return Math.Max(Report(result.Summary.Issues), CheckHeaders(opened.Archive, path));
    }

    /// <summary>Returns the path, or one with a number if it was used before: a.zip and a.7z would otherwise be mixed.</summary>
    private static string Unused(string path, HashSet<string> used)
    {
        string result = path;
        for (int i = 2; !used.Add(result); i++)
        {
            result = $"{path} ({i})";
        }

        return result;
    }

    /// <summary>Does something with all archives that were named. With several, one that fails does not stop the others.</summary>
    private int ForEachArchive(Arguments arguments, Func<string, int> work)
    {
        if (arguments.Names.Count == 0)
        {
            throw new UsageException("Which archive?");
        }

        int result = Succeeded;
        foreach (string path in arguments.Names)
        {
            try
            {
                result = Math.Max(result, work(path));
            }
            catch (Exception e) when (arguments.Names.Count > 1 && e is SevenZipException or IOException or UnauthorizedAccessException)
            {
                error.WriteLine($"{Clean(path)}: {Clean(e.Message)}");
                result = Failed;
            }
        }

        return result;
    }

    private int Create(Arguments arguments, CancellationToken cancellationToken)
    {
        (string target, SourceScan scan) = Scan(arguments, cancellationToken);
        CheckContent(_formats.Find(_formats.FindEncryption(target) is { } around ? target[..^(around.Extension.Length + 1)] : target), scan);
        NewArchive created = Plan(arguments, target, isProtected: arguments.Has("--password") || arguments.Has("--hide-names"));
        OperationSummary summary = WithProgress(arguments, p => created.Encryption is null
            ? created.Format.Create(created.Job(_library.Value, target, scan.Items, p, cancellationToken))
            : WriteBeside(created, scan.Items, source: null, p, cancellationToken));
        Say(arguments, $"Created {Clean(arguments.Names[0])} with {Count(summary.SucceededCount)}");
        return Report([.. scan.Issues, .. summary.Issues]);
    }

    private int Convert(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Names is not [var source, var name])
        {
            throw new UsageException("Name the archive, then the new one.");
        }

        string target = Path.GetFullPath(name);
        NewArchive created;
        OperationSummary written;
        IReadOnlyList<EntryIssue> missing;
        using (OpenedArchive opened = Open(source, arguments, cancellationToken))
        {
            // It is the only copy until the new one is complete, and links may be missing in that.
            CheckNewName(opened, target);
            bool isProtected = CheckProtection(arguments, opened, target);
            SevenZipArchive archive = opened.Archive;
            if (archive.HasErrors)
            {
                throw new SevenZipException($"{source}: {Tr.Get("errors.items.damagedData")}");
            }

            opened.Prepare(archive.Entries);
            created = Plan(arguments, target, isProtected, archive.Comment);
            using var temporary = new TemporaryFolder();
            string unpacked = temporary.CreateSubfolder();
            OperationSummary read = WithProgress(arguments, p => archive.Extract(unpacked, new ExtractOptions(), null, p, cancellationToken));

            // Only links may be missing, such as those that lead out of the archive. Everything else would be lost without a word.
            missing = [.. read.Issues.Where(i => i.Status is EntryStatus.LinkSkipped or EntryStatus.SpecialItemSkipped)];
            SourceScan scan = SourceScan.Run(Directory.EnumerateFileSystemEntries(unpacked).Order(StringComparer.Ordinal), cancellationToken: cancellationToken);
            if (missing.Count < read.Issues.Count || scan.Issues.Count > 0
                || scan.Items.Count(i => !i.IsDirectory) < archive.Entries.Count(e => !e.IsDirectory) - missing.Count)
            {
                Report([.. read.Issues, .. scan.Issues]);
                throw new SevenZipException($"{source}: {Tr.Get("errors.convert.incomplete")}");
            }

            CheckContent(created.Format, scan);
            written = WithProgress(arguments, p => WriteBeside(created, scan.Items, opened.Files[0], p, cancellationToken));
        }

        Say(arguments, $"Created {Clean(name)} with {Count(written.SucceededCount)}");
        return Report(missing);
    }

    private int Rescue(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Names is not [var source, var name])
        {
            throw new UsageException("Name the damaged archive, then the new one.");
        }

        string target = Path.GetFullPath(name);
        using OpenedArchive opened = Open(source, arguments, cancellationToken, isRescue: true);
        CheckNewName(opened, target);
        bool isProtected = CheckProtection(arguments, opened, target);
        SevenZipArchive archive = opened.Archive;
        opened.Prepare(archive.Entries);
        NewArchive created = Plan(arguments, target, isProtected, archive.Comment);
        using var temporary = new TemporaryFolder();
        string unpacked = temporary.CreateSubfolder();
        OperationSummary read = WithProgress(arguments, p => archive.ExtractWhole(unpacked, p, cancellationToken));
        SourceScan scan = SourceScan.Run(Directory.EnumerateFileSystemEntries(unpacked).Order(StringComparer.Ordinal), cancellationToken: cancellationToken);
        if (scan.Items.All(i => i.IsDirectory))
        {
            Report(read.Issues);
            throw new SevenZipException(Tr.Get("errors.rescue.nothing"));
        }

        CheckContent(created.Format, scan);
        OperationSummary written = WithProgress(arguments, p => WriteBeside(created, scan.Items, opened.Files[0], p, cancellationToken));
        Say(arguments, $"Created {Clean(name)} with {Count(written.SucceededCount)}");

        // What a damaged list does not name any more is lost without a name.
        int code = Math.Max(Report([.. read.Issues, .. scan.Issues]), CheckHeaders(archive, source));
        if (!opened.MayBeWrong)
        {
            return code;
        }

        error.WriteLine($"{Clean(name)}: {Tr.Get("dialogs.rescue.mayBeWrong")}");
        return Incomplete;
    }

    private static void CheckNewName(OpenedArchive opened, string target)
    {
        if (opened.Files.Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            throw new UsageException("The new archive needs another name than the old one.");
        }
    }

    /// <summary>Tells if the new archive gets a password. Stops if the old one has one and the user may not know that it gets lost.</summary>
    private bool CheckProtection(Arguments arguments, OpenedArchive opened, string target)
    {
        bool isProtected = arguments.Has("--password") || arguments.Has("--hide-names");
        return !opened.IsProtected || isProtected || arguments.Has("--no-password") || _formats.FindEncryption(target) is not null
            ? isProtected
            : throw new UsageException("The old archive has a password, but the new one would have none. Add --password, or --no-password if you want that.");
    }

    /// <summary>Reads what a new archive will be from its name and the options, before any work is done.</summary>
    private NewArchive Plan(Arguments arguments, string target, bool isProtected, string? comment = null)
    {
        IArchiveEncryption? encryption = _formats.FindEncryption(target);
        string inner = encryption is null ? target : target[..^(encryption.Extension.Length + 1)];
        IOutputFormat format = _formats.Find(inner);
        bool overwrite = arguments.Has("--overwrite");
        if (Directory.Exists(target))
        {
            throw new IOException($"{target} is a folder.");
        }

        if (!overwrite && Path.Exists(target))
        {
            throw new IOException($"{target} already exists. Add --overwrite to replace it.");
        }

        if (isProtected && encryption is null && format.Encryptions.Count == 0)
        {
            throw new UsageException($".{format.Extension} has no password of its own. Name the archive {Path.GetFileName(target)}.age to encrypt it as a whole.");
        }

        if (arguments.Has("--hide-names") && !format.Options.HasFlag(FormatOptions.EncryptNames) && encryption is null)
        {
            throw new UsageException("Only 7z can hide the names.");
        }

        string? password = isProtected || encryption is not null ? passwords.GetNew(Path.GetFileName(target)) : null;
        if (password is not null && (encryption is null ? format.CheckPassword(password) : encryption.CheckPassword(password)) is { } problem)
        {
            throw new UsageException(problem);
        }

        var settings = new CompressionSettings
        {
            Strength = Level(arguments),
            Password = encryption is null ? password : null,
            EncryptNames = encryption is null && arguments.Has("--hide-names"),
            Comment = format.Options.HasFlag(FormatOptions.Comment) ? comment : null,
        };
        return new NewArchive(target, Path.GetFileName(inner), format, encryption, password, settings, overwrite);
    }

    private static void CheckContent(IOutputFormat format, SourceScan scan)
    {
        if (format.HoldsOneFile && scan.Items is not [{ IsDirectory: false }])
        {
            throw new UsageException($".{format.Extension} holds only one file. Use .tar.{format.Extension} for more.");
        }
    }

    /// <summary>Writes an archive in a folder beside its place that only this user can read. It is tested, or encrypted, on the way there.</summary>
    /// <param name="created">The new archive.</param>
    /// <param name="items">What to put in it.</param>
    /// <param name="source">The archive that it is made from, whose download mark it gets. Null if there is none.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Stops the run and leaves nothing behind.</param>
    private OperationSummary WriteBeside(NewArchive created, IReadOnlyList<SourceItem> items, string? source, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        string folder = Path.Combine(Path.GetDirectoryName(created.Path)!, $".{Guid.NewGuid():N}.7zpart");
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        try
        {
            string plain = Path.Combine(folder, created.InnerName);
            OperationSummary summary = created.Format.Create(created.Job(_library.Value, plain, items, progress, cancellationToken) with { Overwrite = false });
            if (source is not null)
            {
                if (!summary.IsSuccess)
                {
                    // The user does not know the folder that the files were unpacked to.
                    Report([.. summary.Issues.Select(i => i with { Path = items.FirstOrDefault(s => s.DiskPath == i.Path)?.ArchivePath ?? i.Path })]);
                    throw new SevenZipException($"{Path.GetFileName(source)}: {Tr.Get("errors.convert.incomplete")}");
                }

                using (SevenZipArchive written = _library.Value.Open(plain, created.Settings.Password, cancellationToken))
                {
                    if (written.HasErrors || !written.Test(null, progress, cancellationToken).IsSuccess)
                    {
                        throw new SevenZipException(Tr.Get("errors.engine.checkFailed"));
                    }
                }

                DownloadMark.Copy(source, plain);
            }

            if (created.Encryption is null)
            {
                File.Move(plain, created.Path, created.Overwrite);
                return summary;
            }

            string encrypted = Path.Combine(folder, Path.GetFileName(created.Path));
            EncryptedFile.Encrypt(created.Encryption, plain, encrypted, created.Password!, overwrite: false, null, cancellationToken);
            if (source is not null)
            {
                DownloadMark.Copy(source, encrypted);
            }

            File.Move(encrypted, created.Path, created.Overwrite);
            return summary;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private int Add(Arguments arguments, CancellationToken cancellationToken)
    {
        (string target, SourceScan scan) = Scan(arguments, cancellationToken);
        using OpenedArchive opened = OpenToEdit(target, arguments, cancellationToken);
        var edit = new ArchiveEdit
        {
            Add = scan.Items,
            OnlyNewer = arguments.Has("--newer"),
            Settings = new CompressionSettings { Strength = Level(arguments) },
        };
        OperationSummary summary = WithProgress(arguments, p => opened.Archive.Update(edit, p, cancellationToken));
        Say(arguments, $"Added {Count(summary.SucceededCount)}");
        return Report([.. scan.Issues, .. summary.Issues]);
    }

    private int Delete(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Names.Count < 2)
        {
            throw new UsageException("Name the archive first, then what to delete from it.");
        }

        using OpenedArchive opened = OpenToEdit(arguments.Names[0], arguments, cancellationToken);
        var entries = new HashSet<ArchiveEntry>(ReferenceEqualityComparer.Instance);
        foreach (string name in arguments.Names.Skip(1))
        {
            // A name that fits nothing is likely a typing mistake, so nothing is deleted then.
            ArchiveEntry[] fits = [.. opened.Archive.Entries.Where(e => NameFilter.Fits(Pattern(name), e, ignoreCase: false))];
            entries.UnionWith(fits.Length > 0 ? fits : throw new SevenZipException($"Nothing was deleted, because nothing in the archive fits {name}."));
        }

        if (arguments.Has("--dry-run"))
        {
            foreach (ArchiveEntry entry in opened.Archive.Entries.Where(entries.Contains))
            {
                output.WriteLine(Show(PathOf(entry) + (entry.IsDirectory ? "/" : "")));
            }

            return Succeeded;
        }

        OperationSummary summary = WithProgress(arguments, p => opened.Archive.Update(new ArchiveEdit { Delete = entries }, p, cancellationToken));
        Say(arguments, $"Deleted {Count(entries.Count)}");
        return Report(summary.Issues);
    }

    private OpenedArchive OpenToEdit(string path, Arguments arguments, CancellationToken cancellationToken)
    {
        OpenedArchive opened = Open(path, arguments, cancellationToken);
        try
        {
            if (!opened.IsWhole || !opened.Archive.CanEdit)
            {
                throw new SevenZipException(Tr.Get("errors.engine.notEditable"));
            }

            opened.Prepare(opened.Archive.Entries);
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>Reads the archive and the files after it, and lists what is in them.</summary>
    private static (string Target, SourceScan Scan) Scan(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Names.Count < 2)
        {
            throw new UsageException("Name the archive first, then the files and folders for it.");
        }

        string[] sources = [.. arguments.Names.Skip(1)];
        foreach (string source in sources)
        {
            // A link that leads nowhere can still be stored.
            if (!Path.Exists(source) && new FileInfo(source).LinkTarget is null)
            {
                throw new FileNotFoundException(Tr.Get("errors.open.missing", source));
            }
        }

        string target = Path.GetFullPath(arguments.Names[0]);
        SourceScan scan = SourceScan.Run(sources, exclude: target, cancellationToken: cancellationToken);
        return scan.Items.Count > 0 ? (target, scan) : throw new SevenZipException("There is nothing to add.");
    }

    private static CompressionStrength Level(Arguments arguments) => arguments.Value("--level") switch
    {
        null or "normal" => CompressionStrength.Normal,
        "store" => CompressionStrength.Store,
        "fastest" => CompressionStrength.Fastest,
        "fast" => CompressionStrength.Fast,
        "maximum" => CompressionStrength.Maximum,
        "ultra" => CompressionStrength.Ultra,
        { } other => throw new UsageException($"Unknown level: {other}"),
    };

    private OpenedArchive Open(string path, Arguments arguments, CancellationToken cancellationToken, bool isRescue = false)
    {
        if (!LinkSource.IsLink(path))
        {
            return OpenedArchive.Open(_library.Value, path, _formats.Encryptions, passwords, arguments.Has("--large-memory"), isRescue, cancellationToken);
        }

        LinkSource source = LinkSource.Connect(path, LinkOptions, cancellationToken);
        if (!source.HasRanges && !arguments.Has("--quiet"))
        {
            // Not with the results, so that other programs get only those.
            error.WriteLine($"{Clean(source.Name)}: The server cannot send parts of it, so all of it is fetched first{(source.Size is { } size ? $" ({Math.Max(1, size >> 20)} MB)" : "")}.");
        }

        return OpenedArchive.Open(_library.Value, source, _formats.Encryptions, passwords, arguments.Has("--large-memory"),
            (link, file) => WithProgress(arguments, p =>
            {
                link.Download(file, p, cancellationToken);
                return true;
            }), cancellationToken);
    }

    /// <summary>Stops commands that only work with files before they take a link for the name of one.</summary>
    private static void CheckNoLinks(IEnumerable<string> names)
    {
        if (names.FirstOrDefault(LinkSource.IsLink) is not null)
        {
            throw new UsageException("This command does not work with links. Download the archive first.");
        }
    }

    /// <summary>A pattern as <see cref="NameFilter"/> wants it: "docs/" is the folder docs.</summary>
    private static string Pattern(string typed) => (OperatingSystem.IsWindows() ? typed.Replace('\\', '/') : typed).TrimEnd('/');

    private static string Single(Arguments arguments) => arguments.Names is [var path] ? path : throw new UsageException("Name one archive.");

    private T WithProgress<T>(Arguments arguments, Func<IProgress<OperationProgress>?, T> work)
    {
        if (arguments.Has("--quiet") || !isTerminal || Console.IsErrorRedirected)
        {
            return work(null);
        }

        using var progress = new TerminalProgress(error);
        return work(progress);
    }

    private void Say(Arguments arguments, string text)
    {
        if (!arguments.Has("--quiet"))
        {
            output.WriteLine(text);
        }
    }

    private int Report(IReadOnlyList<EntryIssue> issues)
    {
        foreach (EntryIssue issue in issues)
        {
            error.WriteLine(Clean(issue.Describe()));
        }

        return issues.Count == 0 ? Succeeded : Incomplete;
    }

    private int CheckHeaders(SevenZipArchive archive, string path)
    {
        if (!archive.HasErrors)
        {
            return Succeeded;
        }

        error.WriteLine($"{Clean(path)}: {Tr.Get("errors.items.damagedData")}");
        return Incomplete;
    }

    private static string Count(int items) => items == 1 ? "1 item" : string.Create(CultureInfo.InvariantCulture, $"{items} items");

    private static string PathOf(ArchiveEntry entry) => (OperatingSystem.IsWindows() ? entry.Path.Replace('\\', '/') : entry.Path).TrimEnd('/');

    private string Show(string path) => isTerminal ? Clean(path) : path;

    /// <summary>Takes out control characters: a name from an archive could otherwise change what the terminal shows.</summary>
    private static string Clean(string text) => text.Any(char.IsControl) ? string.Concat(text.Select(c => char.IsControl(c) ? '?' : c)) : text;
}