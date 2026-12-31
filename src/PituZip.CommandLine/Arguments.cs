namespace PituZip.CommandLine;

/// <summary>Raised for a command that cannot be understood.</summary>
/// <param name="message">What is wrong with it.</param>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>What comes after a command: options and names, in any order.</summary>
internal sealed class Arguments
{
    private readonly Dictionary<string, string> _values = [];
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
                _values[option] = value.Length > 0 ? value : throw new UsageException($"{parts[0]} needs a value.");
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

        Names = names;
    }

    /// <summary>Everything that is not an option.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>True if an option was given.</summary>
    public bool Has(string option) => _switches.Contains(option);

    /// <summary>The value of an option, or null.</summary>
    public string? Value(string option) => _values.GetValueOrDefault(option);
}