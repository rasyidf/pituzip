using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using PituZip.Engine;
using PituZip.Prototypes.DamageBenchmark;

// Usage: see README.md. Writes the tables to results.md and every single run to runs.csv, both in the work folder.
if (args is not [var pituzip, var sevenZip, var work, .. var rest])
{
    Console.Error.WriteLine("usage: DamageBenchmark <PituZip or its dll> <7zz> <empty work folder> [repeats]");
    return 1;
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
int repeats = rest.Length > 0 ? int.Parse(rest[0], CultureInfo.InvariantCulture) : 20;
work = Directory.CreateDirectory(work).FullName;
if (Directory.EnumerateFileSystemEntries(work).Any())
{
    Console.Error.WriteLine($"error: '{work}' is not empty");
    return 1;
}

SevenZipLibrary library = SevenZipLibrary.Load();
var contestants = new Contestants(pituzip, sevenZip, library);
var files = new TestFiles(Directory.CreateDirectory(Path.Combine(work, "files")).FullName);
string archives = Directory.CreateDirectory(Path.Combine(work, "archives")).FullName;
SourceItem[] items = [.. SourceScan.Run(Directory.GetDirectories(files.Folder).Order(StringComparer.Ordinal)).Items];

// Fixed threads, so that the archives are the same on every computer.
Create("zip.zip", "zip", o => o);
Create("7z solid.7z", "7z", o => o);
Create("7z not solid.7z", "7z", o => o with { Solid = false });
Create("tar.tar", "tar", o => o);
CreateWithProgram("tar.gz");
CreateWithProgram("tar.zst");
Create("zip in parts.zip", "zip", o => o with { VolumeBytes = 2_000_000 });
Create("7z in parts.7z", "7z", o => o with { VolumeBytes = 2_000_000 });

// Everything that is run: an archive, what happens to it, and which repeat.
var cases = new List<Case>();
string[] singles = ["zip.zip", "7z solid.7z", "7z not solid.7z", "tar.tar", "tar.tar.gz", "tar.tar.zst"];
IReadOnlyList<Damage> damages = Damage.All(repeats);
for (int a = 0; a < singles.Length; a++)
{
    for (int d = 0; d < damages.Count; d++)
    {
        for (int r = 0; r < damages[d].Repeats; r++)
        {
            int seed = (a * 1_000_000) + (d * 1_000) + r;
            (string archive, Damage damage) = (singles[a], damages[d]);
            cases.Add(new Case(Label(archive), damage.Name, r, folder =>
            {
                string path = Path.Combine(folder, archive);
                File.WriteAllBytes(path, damage.Apply(File.ReadAllBytes(Path.Combine(archives, archive)), new Random(seed)));
                return path;
            }));
        }
    }
}

foreach (string archive in new[] { "zip in parts.zip", "7z in parts.7z" })
{
    string[] parts = [.. Directory.GetFiles(archives, archive + ".*").Order(StringComparer.Ordinal)];
    foreach ((string name, int missing) in new[] { ("None", -1), ("First part missing", 0), ("Middle part missing", parts.Length / 2), ("Last part missing", parts.Length - 1) })
    {
        cases.Add(new Case(Path.GetFileNameWithoutExtension(archive), name, 0, folder =>
        {
            string[] left = [.. parts.Where((_, i) => i != missing)];
            Array.ForEach(left, p => File.Copy(p, Path.Combine(folder, Path.GetFileName(p))));
            return Path.Combine(folder, Path.GetFileName(left[0]));
        }));
    }
}

var runs = new ConcurrentBag<Run>();
var failures = new ConcurrentBag<string>();
int done = 0;
Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, @case =>
{
    foreach (Contestant contestant in contestants.All)
    {
        string folder = Directory.CreateDirectory(Path.Combine(work, $"run-{Guid.NewGuid():N}")).FullName;
        try
        {
            string archive = @case.Prepare(Directory.CreateDirectory(Path.Combine(folder, "archive")).FullName);
            string output = Directory.CreateDirectory(Path.Combine(folder, "output")).FullName;
            ProgramResult result = contestant.Extract(archive, output, Directory.CreateDirectory(Path.Combine(folder, "other")).FullName);
            runs.Add(new Run(@case, contestant.Name, Score.Of(files, output, result), result));
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException)
        {
            failures.Add($"{@case.Archive}, {@case.Damage}, repeat {@case.Repeat}, {contestant.Name}: {e.Message}");
        }

        Directory.Delete(folder, recursive: true);
    }

    int now = Interlocked.Increment(ref done);
    if (now % 50 == 0)
    {
        Console.WriteLine($"{now} of {cases.Count}");
    }
});

Run[] sorted = [.. runs.OrderBy(r => cases.IndexOf(r.Case)).ThenBy(r => r.Program, StringComparer.Ordinal)];
File.WriteAllText(Path.Combine(work, "results.md"), Report.Write(sorted, [.. contestants.All.Select(c => c.Name)], files, failures, Hashes()));
File.WriteAllLines(Path.Combine(work, "runs.csv"), [Report.CsvHeader, .. sorted.Select(Report.ToCsv)]);
Console.WriteLine($"{runs.Count} runs, {failures.Count} failed. See {Path.Combine(work, "results.md")}");
return failures.IsEmpty ? 0 : 1;

void Create(string name, string format, Func<CreateOptions, CreateOptions> change)
{
    OperationSummary summary = library.Create(Path.Combine(archives, name), items, change(new CreateOptions(library.Formats.Single(f => f.Name == format)) { Threads = 4 }));
    if (!summary.IsSuccess)
    {
        throw new InvalidOperationException($"Could not create {name}.");
    }
}

// The engine alone does not make these, as they are two formats in one.
void CreateWithProgram(string extension)
{
    ProgramResult result = contestants.PituZip(["create", Path.Combine(archives, "tar." + extension), .. Directory.GetDirectories(files.Folder).Order(StringComparer.Ordinal)]);
    if (result.ExitCode != 0)
    {
        throw new InvalidOperationException(result.Messages);
    }

    if (extension == "tar.gz")
    {
        // The time in the header, which is when the archive was made.
        using FileStream file = File.OpenWrite(Path.Combine(archives, "tar." + extension));
        file.Position = 4;
        file.Write(new byte[4]);
    }
}

static string Label(string archive) => archive.StartsWith("tar.", StringComparison.Ordinal) ? archive[4..] : Path.GetFileNameWithoutExtension(archive);

IEnumerable<(string Name, long Size, string Hash)> Hashes() => Directory.GetFiles(archives).Order(StringComparer.Ordinal)
    .Select(p => (Path.GetFileName(p), new FileInfo(p).Length, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(p)))));