using System.IO.Enumeration;

namespace PituZip.Engine;

/// <summary>Chooses archive items by name patterns such as "*.jpg; docs".</summary>
/// <param name="include">Patterns to keep. Without any, everything is kept.</param>
/// <param name="exclude">Patterns to leave out.</param>
public sealed class NameFilter(IEnumerable<string> include, IEnumerable<string> exclude)
{
    private readonly string[] _include = [.. include];
    private readonly string[] _exclude = [.. exclude];

    /// <summary>Reads the patterns from text, where semicolons separate them.</summary>
    /// <param name="include">Patterns to keep. Empty keeps everything.</param>
    /// <param name="exclude">Patterns to leave out.</param>
    public NameFilter(string include, string exclude) : this(Split(include), Split(exclude)) { }

    /// <summary>True if there are no patterns.</summary>
    public bool IsEmpty => _include.Length == 0 && _exclude.Length == 0;

    /// <summary>True if an item passes. See <see cref="Fits"/>.</summary>
    public bool Matches(ArchiveEntry entry)
    {
        return (_include.Length == 0 || (!entry.IsDirectory && _include.Any(p => Fits(p, entry)))) && !_exclude.Any(p => Fits(p, entry));
    }

    /// <summary>True if a pattern fits the name of an item or of a folder above it; with a slash, their whole path.</summary>
    /// <param name="pattern">The pattern, with / between folders.</param>
    /// <param name="entry">The item.</param>
    /// <param name="ignoreCase">Treat small and capital letters as the same.</param>
    public static bool Fits(string pattern, ArchiveEntry entry, bool ignoreCase = true)
    {
        string path = OperatingSystem.IsWindows() ? entry.Path.Replace('\\', '/') : entry.Path;
        string[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return pattern.Contains('/')
            ? Enumerable.Range(1, names.Length).Any(n => FileSystemName.MatchesSimpleExpression(pattern, string.Join('/', names[..n]), ignoreCase))
            : names.Any(n => FileSystemName.MatchesSimpleExpression(pattern, n, ignoreCase));
    }

    private static string[] Split(string patterns) => patterns.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}