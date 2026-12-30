using System.Globalization;

namespace SevenZip.Plugins;

/// <summary>Sizes in the style of the app.</summary>
public static class FileSize
{
    /// <summary>Formats a byte count, such as "1.5 MB". Returns an empty string for null.</summary>
    public static string Format(long? bytes)
    {
        if (bytes is not { } value)
        {
            return string.Empty;
        }

        string[] units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];
        double scaled = value;
        int unit = 0;
        while (scaled >= 1024 && unit < units.Length - 1)
        {
            scaled /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.CurrentCulture, $"{scaled.ToString(unit == 0 ? "0" : "0.#", CultureInfo.CurrentCulture)} {units[unit]}");
    }
}

/// <summary>Unix permissions in the style of ls.</summary>
public static class UnixPermissions
{
    /// <summary>Formats permissions, such as "rwxr-xr-x".</summary>
    public static string Format(UnixFileMode mode)
    {
        const string letters = "rwxrwxrwx";
        int bits = (int)mode;
        return string.Concat(letters.Select((letter, i) => (bits & (1 << (8 - i))) != 0 ? letter : '-'));
    }
}