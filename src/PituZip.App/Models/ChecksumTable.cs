using System.Text.RegularExpressions;

namespace PituZip.App.Models;

/// <summary>A checksum of a file.</summary>
/// <param name="Name">Name of the algorithm.</param>
/// <param name="Value">The checksum as hexadecimal digits.</param>
public sealed record ChecksumValue(string Name, string Value);

/// <summary>The checksums of a file, for the window that shows them.</summary>
/// <param name="FileName">Name of the file.</param>
/// <param name="Values">The checksums, at least one.</param>
public sealed partial record ChecksumTable(string FileName, IReadOnlyList<ChecksumValue> Values)
{
    /// <summary>What to copy: one checksum alone, or several with their names.</summary>
    public string Text => Values is [var only] ? only.Value : string.Join(Environment.NewLine, Values.Select(v => $"{v.Name}: {v.Value}"));

    /// <summary>Finds the checksum that is in a text, such as one from a website or a line of a list of checksums.</summary>
    /// <param name="text">What the user entered.</param>
    /// <returns>The checksum that is the same, or null.</returns>
    public ChecksumValue? Find(string text)
    {
        HashSet<string> numbers = [.. Hexadecimal().Matches(text).Select(m => m.Value.ToLowerInvariant())];
        return Values.FirstOrDefault(v => numbers.Contains(v.Value.ToLowerInvariant()));
    }

    [GeneratedRegex(@"(?<![0-9A-Za-z])[0-9A-Fa-f]{8,}(?![0-9A-Za-z])")]
    private static partial Regex Hexadecimal();
}