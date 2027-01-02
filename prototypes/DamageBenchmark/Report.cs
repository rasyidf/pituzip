using System.Text;

namespace PituZip.Prototypes.DamageBenchmark;

/// <summary>One damaged archive.</summary>
/// <param name="Archive">Name of the archive for the tables.</param>
/// <param name="Damage">What happened to it.</param>
/// <param name="Repeat">Number of the repeat, which decides the places of random damage.</param>
/// <param name="Prepare">Writes it into a folder, and returns the path to open.</param>
internal sealed record Case(string Archive, string Damage, int Repeat, Func<string, string> Prepare);

/// <summary>One program with one damaged archive.</summary>
internal sealed record Run(Case Case, string Program, Score Score, ProgramResult Result);

/// <summary>Writes the results as Markdown and CSV.</summary>
internal static class Report
{
    /// <summary>First line of the CSV file.</summary>
    public const string CsvHeader = "archive,damage,repeat,program,exit,wholeFiles,rightBytes,wrongUnnamed,wrongUnwarned,lostUnwarned,lostUnnamed,wrongName,firstMessage";

    /// <summary>One line of the CSV file.</summary>
    public static string ToCsv(Run run)
    {
        Score s = run.Score;
        string message = run.Result.Messages.Split('\n').FirstOrDefault(l => l.Contains("rror", StringComparison.Ordinal) || l.Contains(": ", StringComparison.Ordinal)) ?? "";
        return $"{run.Case.Archive},{run.Case.Damage},{run.Case.Repeat},{run.Program},{run.Result.ExitCode},{s.WholeFiles},{s.RightBytes},{s.WrongUnnamed},{s.WrongUnwarned},{s.LostUnwarned},{s.LostUnnamed},{s.WrongName},\"{message.Trim().Replace('"', '\'')}\"";
    }

    /// <summary>The tables.</summary>
    public static string Write(IReadOnlyList<Run> runs, IReadOnlyList<string> programs, TestFiles files, IReadOnlyCollection<string> failures,
        IEnumerable<(string Name, long Size, string Hash)> archives)
    {
        var text = new StringBuilder();
        text.AppendLine($"{files.Content.Count} files, {files.TotalBytes / 1e6:0.0} MB. {runs.Count} runs.").AppendLine();
        Table(text, "Files that are whole, in percent", runs, programs, r => 100.0 * r.Score.WholeFiles / files.Content.Count);
        Table(text, "Bytes that are right, in percent", runs, programs, r => 100.0 * r.Score.RightBytes / files.TotalBytes);
        text.AppendLine("## Silent damage and loss").AppendLine();
        text.AppendLine("Files in all repeats together. Only rows that are not zero.").AppendLine();
        text.AppendLine("| Archive | Damage | Program | Wrong, and not named | Wrong, without any warning | Missing, without any warning | Whole, but under a damaged name |");
        text.AppendLine("| --- | --- | --- | --- | --- | --- | --- |");
        foreach (IGrouping<(string, string, string), Run> group in runs.GroupBy(r => (r.Case.Archive, r.Case.Damage, r.Program)))
        {
            int unnamed = group.Sum(r => r.Score.WrongUnnamed), wrong = group.Sum(r => r.Score.WrongUnwarned), lost = group.Sum(r => r.Score.LostUnwarned), renamed = group.Sum(r => r.Score.WrongName);
            if (unnamed + wrong + lost + renamed > 0)
            {
                text.AppendLine($"| {group.Key.Item1} | {group.Key.Item2} | {group.Key.Item3} | {unnamed} | {wrong} | {lost} | {renamed} |");
            }
        }

        text.AppendLine().AppendLine("## Crashes and hangs").AppendLine();
        text.AppendLine(failures.Count == 0 ? "None." : string.Join('\n', failures.Select(f => "- " + f)));
        text.AppendLine().AppendLine("## Archives").AppendLine().AppendLine("| File | Bytes | SHA-256 |").AppendLine("| --- | --- | --- |");
        foreach ((string name, long size, string hash) in archives)
        {
            text.AppendLine($"| {name} | {size} | `{hash}` |");
        }

        return text.ToString();
    }

    private static void Table(StringBuilder text, string title, IReadOnlyList<Run> runs, IReadOnlyList<string> programs, Func<Run, double> value)
    {
        text.AppendLine($"## {title}").AppendLine();
        text.AppendLine($"| Archive | Damage | {string.Join(" | ", programs)} |").AppendLine($"| --- | --- |{string.Concat(programs.Select(_ => " --- |"))}");
        foreach (IGrouping<(string, string), Run> group in runs.GroupBy(r => (r.Case.Archive, r.Case.Damage)))
        {
            // Less than all must not look like all.
            string[] cells = [.. programs.Select(p => group.Where(r => r.Program == p).Select(value).DefaultIfEmpty(double.NaN).Average())
                .Select(v => v is > 99.9 and < 100 ? "99.9" : v.ToString("0.0"))];
            text.AppendLine($"| {group.Key.Item1} | {group.Key.Item2} | {string.Join(" | ", cells)} |");
        }

        text.AppendLine();
    }
}