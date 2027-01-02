using System.Diagnostics;

using PituZip.Engine;

namespace PituZip.Prototypes.DamageBenchmark;

/// <summary>What a program left in the folder, and everything it said.</summary>
/// <param name="ExitCode">The worst exit code of all steps.</param>
/// <param name="Messages">All output.</param>
internal sealed record ProgramResult(int ExitCode, string Messages);

/// <summary>A way to get files out of a damaged archive.</summary>
/// <param name="Name">Name for the tables.</param>
/// <param name="Extract">Gets the archive, an empty folder for the files and one for other things.</param>
internal sealed record Contestant(string Name, Func<string, string, string, ProgramResult> Extract);

/// <summary>Runs PituZip and 7-Zip as a user does: as programs, of which only the files, the messages and the exit code count.</summary>
/// <param name="pituzip">The program of PituZip, or its dll.</param>
/// <param name="sevenZip">The command line program of 7-Zip.</param>
/// <param name="library">To read what Rescue wrote, which is not damaged.</param>
internal sealed class Contestants(string pituzip, string sevenZip, SevenZipLibrary library)
{
    private const int TimeoutMilliseconds = 120_000;

    /// <summary>All of them, in the order of the tables.</summary>
    public IReadOnlyList<Contestant> All =>
    [
        new("PituZip", (archive, output, _) => PituZip("extract", archive, "--output", output)),
        new("PituZip Rescue", Rescue),
        new("7-Zip", SevenZip),
    ];

    /// <summary>Runs PituZip on the command line.</summary>
    public ProgramResult PituZip(params string[] arguments) =>
        pituzip.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? Run("dotnet", [pituzip, .. arguments]) : Run(pituzip, arguments);

    private ProgramResult Rescue(string archive, string output, string work)
    {
        // A zip has a checksum for each file, and can hold everything that the test files have.
        string rescued = Path.Combine(work, "rescued.zip");
        ProgramResult result = PituZip("rescue", archive, rescued);
        if (File.Exists(rescued))
        {
            using SevenZipArchive saved = library.Open(rescued);
            if (saved.HasErrors || !saved.Extract(output).IsSuccess)
            {
                throw new InvalidOperationException($"Rescue wrote a damaged archive from '{archive}'.");
            }
        }

        return result;
    }

    private ProgramResult SevenZip(string archive, string output, string work)
    {
        bool isTarInside = Path.GetFileName(archive).Contains(".tar.", StringComparison.Ordinal);
        ProgramResult first = Run(sevenZip, ["x", "-y", "-bd", "-o" + (isTarInside ? work : output), archive]);
        if (!isTarInside || Directory.GetFiles(work, "*.tar") is not [var tar])
        {
            return first;
        }

        // It keeps a tar that is damaged, and a user would go on with it.
        ProgramResult second = Run(sevenZip, ["x", "-y", "-bd", "-o" + output, tar]);
        return new ProgramResult(Math.Max(first.ExitCode, second.ExitCode), first.Messages + second.Messages);
    }

    private static ProgramResult Run(string program, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync(), error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeoutMilliseconds))
        {
            process.Kill();
            throw new TimeoutException($"{program} {string.Join(' ', start.ArgumentList)}");
        }

        // A program that a signal ended has crashed, and that is a finding of its own.
        return process.ExitCode is >= 128 or < 0
            ? throw new InvalidOperationException($"Crash with exit code {process.ExitCode}: {program} {string.Join(' ', start.ArgumentList)}\n{error.Result}")
            : new ProgramResult(process.ExitCode, output.Result + error.Result);
    }
}