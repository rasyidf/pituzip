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

    /// <summary>True if an item passes. A pattern fits a file name or any folder above it; with a slash, the whole path.</summary>
    public bool Matches(ArchiveEntry entry)
    {
        string path = OperatingSystem.IsWindows() ? entry.Path.Replace('\\', '/') : entry.Path;
        string[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return (_include.Length == 0 || (!entry.IsDirectory && _include.Any(Fits))) && !_exclude.Any(Fits);

        bool Fits(string pattern) => pattern.Contains('/')
            ? FileSystemName.MatchesSimpleExpression(pattern, path)
            : names.Any(n => FileSystemName.MatchesSimpleExpression(pattern, n));
    }

    private static string[] Split(string patterns) => patterns.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}