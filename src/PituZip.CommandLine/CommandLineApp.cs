using System.Globalization;
using System.Reflection;
using System.Text;

using PituZip.Engine;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.CommandLine;

/// <summary>PituZip without a window: lists, tests, extracts, creates and adds to archives.</summary>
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

          list <archive>                 Show what is in an archive
          test <archives>                Check that archives are not damaged
          extract <archive> [patterns]   Extract everything, or what fits, such as "*.jpg" or docs
          create <archive> <files>       Create an archive. Its name says the format, such as a.7z or a.tar.gz
          add <archive> <files>          Add files to a 7z, zip or tar archive, or replace them
          help, --version

        list
          --names                Only the paths, one in each line

        extract
          -o, --output <folder>  Where to. Without it, the current folder
          --overwrite            Replace files that exist. Without it, they stay and are listed
          --rename               Keep both, with a number in the name of the new file
          --large-memory         Allow archives that need more than 4 GB, or half of the memory

        create, add
          -p, --password         Protect the new archive, with AES-256. For other formats than 7z and zip,
                                 add .age to the name, such as a.tar.gz.age
          --hide-names           Also hide the names of the files. Only for 7z
          --level <level>        store, fastest, fast, normal, maximum or ultra
          --overwrite            create: replace an archive that exists
          --newer                add: only files that are new, or newer than those in the archive

        All commands
          -q, --quiet            Only show problems
          --                     Everything after it is a name

        A password comes from the variable PITUZIP_PASSWORD. Without it, PituZip asks in the terminal.
        The exit code is 0 if all went well, 1 if something was left out or is damaged, and 2 if it failed.
        Any other file or option opens the window.
        """;

    private readonly Lazy<SevenZipLibrary> _library = new(() => SevenZipLibrary.Load());
    private readonly OutputFormats _formats = new();

    /// <summary>True if the arguments are for this, and not for the window.</summary>
    /// <param name="arguments">The arguments of the program.</param>
    public static bool IsCommand(IReadOnlyList<string> arguments) =>
        arguments.Count > 0 && arguments[0] is "list" or "test" or "extract" or "create" or "add" or "help" or "--help" or "-h" or "--version";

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

            return arguments[0] switch
            {
                "list" => List(new Arguments(rest, ["--names", "--quiet"], []), cancellationToken),
                "test" => Test(new Arguments(rest, ["--quiet"], []), cancellationToken),
                "extract" => Extract(new Arguments(rest, ["--overwrite", "--rename", "--large-memory", "--quiet"], ["--output"]), cancellationToken),
                "create" => Create(new Arguments(rest, ["--password", "--hide-names", "--overwrite", "--quiet"], ["--level"]), cancellationToken),
                "add" => Add(new Arguments(rest, ["--newer", "--quiet"], ["--level"]), cancellationToken),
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
        using OpenedArchive opened = Open(Single(arguments), cancellationToken);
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

    private int Test(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Names.Count == 0)
        {
            throw new UsageException("Which archive?");
        }

        int result = Succeeded;
        foreach (string path in arguments.Names)
        {
            int code;
            try
            {
                using OpenedArchive opened = Open(path, cancellationToken);
                opened.Unlock(opened.Archive.Entries);
                OperationSummary summary = WithProgress(arguments, p => opened.Archive.Test(null, p, cancellationToken));
                code = Math.Max(Report(summary.Issues), CheckHeaders(opened.Archive, path));
            }
            catch (Exception e) when (arguments.Names.Count > 1 && e is SevenZipException or IOException or UnauthorizedAccessException)
            {
                error.WriteLine($"{Clean(path)}: {Clean(e.Message)}");
                code = Failed;
            }

            Say(arguments, $"{Clean(path)}: {(code == Succeeded ? "no problems" : "has problems")}");
            result = Math.Max(result, code);
        }

        return result;
    }

    private int Extract(Arguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.Names.Count == 0)
        {
            throw new UsageException("Which archive?");
        }

        if (arguments.Has("--overwrite") && arguments.Has("--rename"))
        {
            throw new UsageException("--overwrite and --rename exclude each other.");
        }

        using OpenedArchive opened = Open(arguments.Names[0], cancellationToken);
        SevenZipArchive archive = opened.Archive;
        var filter = new NameFilter(arguments.Names.Skip(1).Select(n => (OperatingSystem.IsWindows() ? n.Replace('\\', '/') : n).TrimEnd('/')), []);
        ArchiveEntry[] entries = [.. archive.Entries.Where(filter.Matches)];
        if (entries.Length == 0 && !filter.IsEmpty)
        {
            throw new SevenZipException("Nothing in the archive fits.");
        }

        long needed = MemoryEstimate.ToExtract(entries);
        if (needed > MemoryEstimate.DefaultLimit && !arguments.Has("--large-memory"))
        {
            throw new SevenZipException($"This needs {needed >> 20} MB of memory. If you trust the archive, add --large-memory.");
        }

        opened.Unlock(entries);
        var options = new ExtractOptions
        {
            Overwrite = arguments.Has("--overwrite") ? OverwriteMode.Overwrite : arguments.Has("--rename") ? OverwriteMode.Rename : OverwriteMode.Skip,
        };
        OperationSummary summary = WithProgress(arguments,
            p => archive.Extract(arguments.Value("--output") ?? Environment.CurrentDirectory, options, entries, p, cancellationToken));
        Say(arguments, $"Extracted {Count(summary.SucceededCount)}");
        return Math.Max(Report(summary.Issues), CheckHeaders(archive, arguments.Names[0]));
    }

    private int Create(Arguments arguments, CancellationToken cancellationToken)
    {
        (string target, SourceScan scan) = Scan(arguments, cancellationToken);
        IArchiveEncryption? encryption = _formats.FindEncryption(target);
        string inner = encryption is null ? target : target[..^(encryption.Extension.Length + 1)];
        IOutputFormat format = _formats.Find(inner);
        bool overwrite = arguments.Has("--overwrite");
        if (!overwrite && Path.Exists(target))
        {
            throw new IOException($"{target} already exists. Add --overwrite to replace it.");
        }

        if (format.HoldsOneFile && scan.Items is not [{ IsDirectory: false }])
        {
            throw new UsageException($".{format.Extension} holds only one file. Use .tar.{format.Extension} for more.");
        }

        bool isProtected = arguments.Has("--password") || arguments.Has("--hide-names") || encryption is not null;
        if (isProtected && encryption is null && format.Encryptions.Count == 0)
        {
            throw new UsageException($".{format.Extension} has no password of its own. Name the archive {Path.GetFileName(target)}.age to encrypt it as a whole.");
        }

        if (arguments.Has("--hide-names") && !format.Options.HasFlag(FormatOptions.EncryptNames) && encryption is null)
        {
            throw new UsageException("Only 7z can hide the names.");
        }

        string? password = isProtected ? passwords.GetNew(Path.GetFileName(target)) : null;
        if (password is not null && (encryption is null ? format.CheckPassword(password) : encryption.CheckPassword(password)) is { } problem)
        {
            throw new UsageException(problem);
        }

        var settings = new CompressionSettings
        {
            Strength = Level(arguments),
            Password = encryption is null ? password : null,
            EncryptNames = arguments.Has("--hide-names"),
        };
        OperationSummary summary = WithProgress(arguments, progress =>
        {
            var job = new OutputJob(_library.Value, target, scan.Items, settings, overwrite, progress, cancellationToken);
            return encryption is null ? format.Create(job) : CreateEncrypted(format, encryption, job, inner, password!);
        });
        Say(arguments, $"Created {Clean(arguments.Names[0])} with {Count(summary.SucceededCount)}");
        return Report([.. scan.Issues, .. summary.Issues]);
    }

    /// <summary>Creates the archive in a folder that only this user can read, and encrypts it to its place.</summary>
    private static OperationSummary CreateEncrypted(IOutputFormat format, IArchiveEncryption encryption, OutputJob job, string inner, string password)
    {
        string folder = Path.Combine(Path.GetDirectoryName(job.Path)!, $".{Guid.NewGuid():N}.7zpart");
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
            string plain = Path.Combine(folder, Path.GetFileName(inner));
            OperationSummary summary = format.Create(job with { Path = plain, Overwrite = false });
            EncryptedFile.Encrypt(encryption, plain, job.Path, password, job.Overwrite, null, job.CancellationToken);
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
        using OpenedArchive opened = Open(target, cancellationToken);
        if (!opened.IsWhole || !opened.Archive.CanEdit)
        {
            throw new SevenZipException(Tr.Get("errors.engine.notEditable"));
        }

        opened.Unlock(opened.Archive.Entries);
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

    private OpenedArchive Open(string path, CancellationToken cancellationToken) =>
        OpenedArchive.Open(_library.Value, path, _formats.Encryptions, passwords, cancellationToken);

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