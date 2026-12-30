using System.Globalization;
using System.Text.RegularExpressions;

namespace SevenZip.App.Services;

/// <summary>Reads the size of the parts of a split archive, such as "100 MB" or "1.5g".</summary>
public static partial class VolumeSize
{
    /// <summary>Smaller parts would only make a flood of files.</summary>
    private const long Minimum = 64 << 10;

    /// <summary>Common sizes, for a menu.</summary>
    public static IReadOnlyList<string> Presets { get; } = ["10 MB", "25 MB", "100 MB", "700 MB", "1 GB", "4095 MB", "8 GB"];

    /// <summary>Reads a size. Returns false if the text is not one; empty text is valid and means not to split.</summary>
    public static bool TryParse(string? text, out long? bytes)
    {
        bytes = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (Pattern().Match(text) is not { Success: true } match
            || !double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number))
        {
            return false;
        }

        int shift = char.ToLowerInvariant(match.Groups[2].Value[0]) switch { 'k' => 10, 'm' => 20, 'g' => 30, _ => 40 };
        double size = number * (1L << shift);
        if (size is < Minimum or > long.MaxValue / 2)
        {
            return false;
        }

        bytes = (long)size;
        return true;
    }

    [GeneratedRegex(@"^\s*(\d+(?:[.,]\d+)?)\s*([kmgt])i?b?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}