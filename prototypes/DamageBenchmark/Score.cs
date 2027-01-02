namespace PituZip.Prototypes.DamageBenchmark;

/// <summary>What came out of one damaged archive, compared with the original files.</summary>
/// <param name="WholeFiles">Files that are the same as the original.</param>
/// <param name="RightBytes">Bytes that are right, also in files that are not whole.</param>
/// <param name="WrongUnnamed">Wrong files on the disk that no message names.</param>
/// <param name="WrongUnwarned">Wrong files on the disk although the program reported no problem at all.</param>
/// <param name="LostUnwarned">Missing files although the program reported no problem at all.</param>
/// <param name="LostUnnamed">Missing files that no message names.</param>
/// <param name="WrongName">Files with the right content under a name that was never in the archive.</param>
internal sealed record Score(int WholeFiles, long RightBytes, int WrongUnnamed, int WrongUnwarned, int LostUnwarned, int LostUnnamed, int WrongName)
{
    /// <summary>Compares a folder with the original files. What the program said only counts for what is wrong or missing.</summary>
    public static Score Of(TestFiles files, string output, ProgramResult result)
    {
        bool warned = result.ExitCode != 0;
        string messages = result.Messages.Replace('\\', '/');
        int whole = 0, wrongUnnamed = 0, wrong = 0, lost = 0, lostUnnamed = 0, wrongName = 0;
        long right = 0;
        foreach ((string name, byte[] original) in files.Content)
        {
            bool isNamed = messages.Contains(name, StringComparison.Ordinal);
            string path = Path.Combine(output, name);
            if (!File.Exists(path))
            {
                lost++;
                lostUnnamed += isNamed ? 0 : 1;
                continue;
            }

            byte[] actual = File.ReadAllBytes(path);
            right += TestFiles.CountRight(original, actual);
            if (actual.AsSpan().SequenceEqual(original))
            {
                whole++;
                continue;
            }

            wrong++;
            wrongUnnamed += isNamed ? 0 : 1;
        }

        // A damaged name makes a file that was never in the archive.
        foreach (string path in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(output, path).Replace('\\', '/');
            if (files.Content.ContainsKey(name))
            {
                continue;
            }

            byte[] actual = File.ReadAllBytes(path);
            if (files.Content.Values.Any(c => c.AsSpan().SequenceEqual(actual)))
            {
                wrongName++;
            }
            else
            {
                wrong++;
                wrongUnnamed += messages.Contains(name, StringComparison.Ordinal) ? 0 : 1;
            }
        }

        return new Score(whole, right, wrongUnnamed, warned ? 0 : wrong, warned ? 0 : lost, lostUnnamed, wrongName);
    }
}