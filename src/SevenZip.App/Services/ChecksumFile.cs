using System.Text;
using System.Text.RegularExpressions;

using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Services;

/// <summary>What checking one file of a list found.</summary>
public enum ChecksumState
{
    /// <summary>The file has the listed checksum.</summary>
    Match,

    /// <summary>The file has another checksum.</summary>
    Different,

    /// <summary>The file is not there.</summary>
    Missing,

    /// <summary>The file could not be read.</summary>
    Unreadable,

    /// <summary>The path leads out of the folder of the list, so the file was not read.</summary>
    Outside,

    /// <summary>The app does not know the algorithm.</summary>
    UnknownAlgorithm,
}

/// <summary>A line of a checksum file.</summary>
/// <param name="Name">Path of the file, relative to the folder of the list.</param>
/// <param name="Value">The checksum as hexadecimal digits.</param>
/// <param name="Algorithm">Id of the algorithm, or null if the app does not know it.</param>
public sealed record ChecksumLine(string Name, string Value, string? Algorithm);

/// <summary>What was found for a line of a checksum file.</summary>
/// <param name="Name">Path of the file, as listed.</param>
/// <param name="State">The result.</param>
public sealed record ChecksumResult(string Name, ChecksumState State);

/// <summary>
/// Reads and writes lists of checksums such as "archive.zip.sha256" and "SHA256SUMS", in the form that sha256sum and shasum use.
/// </summary>
public static partial class ChecksumFile
{
    /// <summary>Extension of the lists that the app writes, with the dot.</summary>
    public const string Extension = ".sha256";

    // Far more than any real list, and little enough to read at once.
    private const long MaxSize = 64 << 20;

    private static readonly string[] Extensions = [".sha256", ".sha512", ".sha1", ".md5"];

    /// <summary>True if a file has a name that is usual for lists of checksums.</summary>
    public static bool HasUsualName(string path)
    {
        string name = Path.GetFileName(path);
        return Extensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase) || name.EndsWith(e + "sum", StringComparison.OrdinalIgnoreCase)
            || name.Equals(e[1..] + "sums", StringComparison.OrdinalIgnoreCase) || name.Equals(e[1..] + "sums.txt", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Computes the checksums of files and lists them in a new file, which replaces an older one.</summary>
    /// <param name="listPath">The file to write, in the same folder as the others.</param>
    /// <param name="files">The files to list.</param>
    /// <param name="sha256">The algorithm.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Stops the run. Nothing is written then.</param>
    public static void Create(string listPath, IReadOnlyList<string> files, ChecksumAlgorithm sha256,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var total = new TotalProgress(files, progress);
        var text = new StringBuilder();
        foreach (string file in files)
        {
            string value = Checksum.Compute(file, [sha256], total.Next(file), cancellationToken)[0];

            // As sha256sum does it: a line with an escaped name starts with a backslash.
            string name = Path.GetFileName(file);
            string escaped = name.Replace(@"\", @"\\").Replace("\n", @"\n").Replace("\r", @"\r");
            text.Append(escaped == name ? "" : @"\").Append(value).Append("  ").Append(escaped).Append('\n');
        }

        File.WriteAllText(listPath, text.ToString());
    }

    /// <summary>Reads the lines of a list. Those that are not checksums, such as comments and signatures, are left out.</summary>
    /// <param name="listPath">The checksum file.</param>
    /// <exception cref="IOException">The file cannot be read or is far too large.</exception>
    public static IReadOnlyList<ChecksumLine> Read(string listPath)
    {
        if (new FileInfo(listPath).Length > MaxSize)
        {
            throw new IOException($"{Path.GetFileName(listPath)} is too large to be a list of checksums.");
        }

        var lines = new List<ChecksumLine>();
        foreach (string line in File.ReadLines(listPath))
        {
            if (Tagged().Match(line) is { Success: true } tagged)
            {
                string value = tagged.Groups[3].Value;
                string algorithm = tagged.Groups[1].Value.Replace("-", "").ToLowerInvariant();
                lines.Add(new ChecksumLine(tagged.Groups[2].Value, value, algorithm == AlgorithmOf(value) ? algorithm : null));
            }
            else if (Plain().Match(line) is { Success: true } plain)
            {
                string name = plain.Groups[3].Value;
                lines.Add(new ChecksumLine(plain.Groups[1].Length > 0 ? Unescape(name) : name, plain.Groups[2].Value, AlgorithmOf(plain.Groups[2].Value)));
            }
            else if (Alone().Match(line) is { Success: true } alone && Path.GetFileNameWithoutExtension(listPath) is { Length: > 0 } file)
            {
                // Some sites publish archive.zip.sha256 with nothing but the checksum.
                lines.Add(new ChecksumLine(file, alone.Groups[1].Value, AlgorithmOf(alone.Groups[1].Value)));
            }
        }

        return lines;
    }

    /// <summary>Compares files with their listed checksums.</summary>
    /// <param name="listPath">The checksum file. Its folder is where the files are looked for.</param>
    /// <param name="lines">The lines of the list.</param>
    /// <param name="algorithms">The algorithms the app knows.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    public static IReadOnlyList<ChecksumResult> Check(string listPath, IReadOnlyList<ChecksumLine> lines,
        IReadOnlyList<ChecksumAlgorithm> algorithms, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(listPath))!;
        string?[] paths = [.. lines.Select(l => Locate(folder, l.Name))];
        var total = new TotalProgress(paths.OfType<string>(), progress);
        var results = new List<ChecksumResult>();
        foreach ((ChecksumLine line, string? path) in lines.Zip(paths))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ChecksumState state;
            if (path is null)
            {
                state = ChecksumState.Outside;
            }
            else if (algorithms.FirstOrDefault(a => a.Id == line.Algorithm) is not { } algorithm)
            {
                state = ChecksumState.UnknownAlgorithm;
            }
            else if (!File.Exists(path))
            {
                state = ChecksumState.Missing;
            }
            else
            {
                try
                {
                    string value = Checksum.Compute(path, [algorithm], total.Next(path), cancellationToken)[0];
                    state = value.Equals(line.Value, StringComparison.OrdinalIgnoreCase) ? ChecksumState.Match : ChecksumState.Different;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    state = ChecksumState.Unreadable;
                }
            }

            results.Add(new ChecksumResult(line.Name, state));
        }

        return results;
    }

    /// <summary>Full path of a listed file, or null if it is not below the folder: a list from elsewhere must not pick any file.</summary>
    private static string? Locate(string folder, string name)
    {
        try
        {
            string path = Path.GetFullPath(name, folder);
            return path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + (Path.EndsInDirectorySeparator(folder) ? "" : Path.DirectorySeparatorChar),
                StringComparison.Ordinal) ? path : null;
        }
        catch (ArgumentException)
        {
            // A character that no path can have.
            return null;
        }
    }

    private static string? AlgorithmOf(string value) => value.Length switch { 32 => "md5", 40 => "sha1", 64 => "sha256", 128 => "sha512", _ => null };

    private static string Unescape(string name) =>
        Escape().Replace(name, m => m.Value switch { @"\n" => "\n", @"\r" => "\r", _ => @"\" });

    // SHA256 (name) = digits, as written by BSD tools and "sha256sum --tag".
    [GeneratedRegex(@"^([A-Za-z0-9/-]+) ?\((.+)\) ?= ?([0-9A-Fa-f]{32,128})\s*$")]
    private static partial Regex Tagged();

    // digits, then two spaces, or a space and a star, then the name. Some tools use other spaces.
    [GeneratedRegex(@"^(\\?)([0-9A-Fa-f]{32,128})(?: [ *]|\s+)(.*\S.*)$")]
    private static partial Regex Plain();

    [GeneratedRegex(@"^\s*([0-9A-Fa-f]{32,128})\s*$")]
    private static partial Regex Alone();

    [GeneratedRegex(@"\\[nr\\]")]
    private static partial Regex Escape();

    /// <summary>Turns the progress of single files into that of all.</summary>
    private sealed class TotalProgress(IEnumerable<string> files, IProgress<OperationProgress>? target) : IProgress<OperationProgress>
    {
        private readonly ulong _total = (ulong)files.Select(f => new FileInfo(f)).Where(f => f.Exists).Sum(f => f.Length);
        private ulong _before;
        private ulong _current;
        private string? _name;

        public TotalProgress Next(string file)
        {
            _before += _current;
            _current = 0;
            _name = Path.GetFileName(file);
            return this;
        }

        public void Report(OperationProgress value)
        {
            _current = value.Completed;
            target?.Report(value with { Completed = _before + _current, Total = _total, CurrentPath = _name });
        }
    }
}