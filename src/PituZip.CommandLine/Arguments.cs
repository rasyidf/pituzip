namespace PituZip.CommandLine;

/// <summary>Raised for a command that cannot be understood.</summary>
/// <param name="message">What is wrong with it.</param>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>What comes after a command: options and names, in any order.</summary>
internal sealed class Arguments
{
    private readonly Dictionary<string, List<string>> _values = [];
    private readonly HashSet<string> _switches = [];

    /// <summary>Reads the words after a command.</summary>
    /// <param name="words">The words. After "--", everything is a name.</param>
    /// <param name="switches">Options without a value that the command knows.</param>
    /// <param name="valued">Options that need a value.</param>
    public Arguments(IEnumerable<string> words, string[] switches, string[] valued)
    {
        var names = new List<string>();
        var queue = new Queue<string>(words);
        while (queue.TryDequeue(out string? word))
        {
            if (word == "--")
            {
                names.AddRange(queue);
                break;
            }

            if (word.Length < 2 || word[0] != '-')
            {
                names.Add(word);
                continue;
            }

            string[] parts = word.StartsWith("--", StringComparison.Ordinal) ? word.Split('=', 2) : [word];
            string option = parts[0] switch { "-o" => "--output", "-p" => "--password", "-q" => "--quiet", _ => parts[0] };
            if (valued.Contains(option))
            {
                string value = parts.Length == 2 ? parts[1]
                    : queue.TryDequeue(out string? next) ? next : throw new UsageException($"{word} needs a value.");
                if (value.Length == 0)
                {
                    throw new UsageException($"{parts[0]} needs a value.");
                }

                _values.TryAdd(option, []);
                _values[option].Add(value);
            }
            else if (switches.Contains(option) && parts.Length == 1)
            {
                _switches.Add(option);
            }
            else
            {
                throw new UsageException(option.StartsWith("-p", StringComparison.Ordinal) || option == "--password"
                    ? "Do not write the password in the command, where other users can see it. Put it in PITUZIP_PASSWORD, or let PituZip ask."
                    : $"Unknown option: {word}");
            }
        }

        Names = OperatingSystem.IsWindows() ? [.. FindFiles(names)] : names;
    }

    /// <summary>Everything that is not an option.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>True if an option was given.</summary>
    public bool Has(string option) => _switches.Contains(option);

    /// <summary>The value of an option, or null. The last one counts.</summary>
    public string? Value(string option) => Values(option) is [.., var last] ? last : null;

    /// <summary>All values of an option that can be given several times.</summary>
    public IReadOnlyList<string> Values(string option) => _values.GetValueOrDefault(option) ?? [];

    /// <summary>Finds the files for names such as "*.zip". The shells of Windows leave that to the program.</summary>
    /// <param name="names">Names as they were typed. Those that fit nothing stay as they are.</param>
    public static IEnumerable<string> FindFiles(IEnumerable<string> names) => names.SelectMany(name =>
    {
        string pattern = Path.GetFileName(name);
        string folder = Path.GetDirectoryName(name) is { Length: > 0 } parent ? parent : ".";
        if (pattern.AsSpan().IndexOfAny('*', '?') < 0 || !Directory.Exists(folder))
        {
            return [name];
        }

        string[] found = [.. Directory.EnumerateFileSystemEntries(folder, pattern).Order(StringComparer.OrdinalIgnoreCase)
            .Select(f => folder == "." ? Path.GetFileName(f) : f)];
        return found.Length > 0 ? found : [name];
    });
}