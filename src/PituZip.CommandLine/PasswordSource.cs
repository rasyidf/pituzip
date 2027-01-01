using System.Text;

using PituZip.Engine;

namespace PituZip.CommandLine;

/// <summary>Gets a password from the environment, or from the user if there is one.</summary>
/// <param name="error">Where to ask, so that the question does not end up in the output.</param>
/// <param name="ask">Shows a question and returns the answer. Null if nobody can answer.</param>
public sealed class PasswordSource(TextWriter error, Func<string>? ask)
{
    /// <summary>Name of the environment variable.</summary>
    public const string Variable = "PITUZIP_PASSWORD";

    /// <summary>Name of the environment variable for new archives, if they get another password than the old one.</summary>
    public const string NewVariable = "PITUZIP_NEW_PASSWORD";

    /// <summary>Asks in the terminal, without showing what is typed.</summary>
    public static PasswordSource Terminal { get; } = new(Console.Error, Console.IsInputRedirected ? null : ReadHidden);

    /// <summary>The password of an archive.</summary>
    /// <param name="name">Name of the archive.</param>
    internal string Get(string name) => Read(Variable) ?? Ask($"Password for {name}: ");

    /// <summary>The password for a new archive, typed twice.</summary>
    /// <param name="name">Name of the archive.</param>
    internal string GetNew(string name)
    {
        if ((Read(NewVariable) ?? Read(Variable)) is { } known)
        {
            return known;
        }

        string password = Ask($"New password for {name}: ");
        return Ask("The same again: ") == password ? password : throw new UsageException("The passwords are different.");
    }

    private static string? Read(string variable) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value : null;

    private string Ask(string question)
    {
        if (ask is null)
        {
            throw new UsageException($"A password is needed. Put it in {Variable}, or run this in a terminal.");
        }

        error.Write(question);
        string answer = ask();
        error.WriteLine();
        return answer.Length > 0 ? answer : throw new UsageException("The password is empty.");
    }

    private static string ReadHidden()
    {
        var text = new StringBuilder();
        bool before = Console.TreatControlCAsInput;
        Console.TreatControlCAsInput = true;
        try
        {
            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                if (key is { Key: ConsoleKey.C, Modifiers: ConsoleModifiers.Control })
                {
                    throw new OperationCanceledException();
                }

                if (key.Key == ConsoleKey.Enter)
                {
                    return text.ToString();
                }

                if (key.Key == ConsoleKey.Backspace)
                {
                    text.Length = Math.Max(0, text.Length - 1);
                }
                else if (!char.IsControl(key.KeyChar))
                {
                    text.Append(key.KeyChar);
                }
            }
        }
        finally
        {
            Console.TreatControlCAsInput = before;
        }
    }
}