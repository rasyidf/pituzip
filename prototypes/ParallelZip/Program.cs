using System.Diagnostics;
using System.Globalization;

using PituZip.Engine;
using PituZip.Prototypes.ParallelZip;

// The deprecated writer is still needed to compare levels and sizes of pieces.
#pragma warning disable CS0618

// Usage: see README.md. Prints one Markdown table for creating and one for extracting.
if (args is not [var source, var work, .. var rest] || !Path.Exists(source))
{
    Console.Error.WriteLine("usage: ParallelZip <file or folder> <empty work folder> [runs] [chunks | prototype]");
    return 1;
}

int runs = rest.Length > 0 ? int.Parse(rest[0], CultureInfo.InvariantCulture) : 3;
bool chunksOnly = rest.Contains("chunks");
bool prototypeOnly = rest.Contains("prototype");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
SevenZipLibrary library = SevenZipLibrary.Load();
ArchiveFormat zip = library.Formats.Single(f => f.Name == "zip");
ArchiveFormat sevenZip = library.Formats.Single(f => f.Name == "7z");
work = Directory.CreateDirectory(work).FullName;
if (Directory.EnumerateFileSystemEntries(work).Any())
{
    Console.Error.WriteLine($"error: '{work}' is not empty");
    return 1;
}

SourceScan scan = SourceScan.Run([source]);
long total = scan.Items.Sum(i => i.Size);

// Reads everything once, so that no run pays for a cold disk cache.
foreach (SourceItem item in scan.Items.Where(i => !i.IsDirectory))
{
    using FileStream file = File.OpenRead(item.DiskPath);
    file.CopyTo(Stream.Null);
}

(string Name, Action<string> Create)[] creators = chunksOnly
    ? [.. new[] { 128, 256, 512, 1024, 4096, 16384 }.Select(kb => ($"{kb} KiB pieces.zip", Prototype(6, kb << 10)))]
    :
    [
        ("7-Zip zip level 1.zip", Engine(zip, CompressionStrength.Fastest, "x=1")),
        ("7-Zip zip level 5.zip", Engine(zip, CompressionStrength.Normal, "x=5")),
        ("App zip Fastest.zip", Engine(zip, CompressionStrength.Fastest)),
        ("App zip Normal.zip", Engine(zip, CompressionStrength.Normal)),
        ("App zip Normal, 1 thread.zip", Engine(zip, CompressionStrength.Normal, threads: 1)),
        ("Prototype zip level 1.zip", Prototype(1)),
        ("Prototype zip level 6.zip", Prototype(6)),
        ("Prototype zip level 9.zip", Prototype(9)),
        ("7-Zip 7z level 1.7z", Engine(sevenZip, CompressionStrength.Fastest)),
        ("7-Zip 7z level 5.7z", Engine(sevenZip, CompressionStrength.Normal)),
    ];

if (prototypeOnly)
{
    creators = [.. creators.Where(c => c.Name.StartsWith("Prototype", StringComparison.Ordinal))];
}

Console.WriteLine($"{Path.GetFileName(source)}: {scan.Items.Count(i => !i.IsDirectory)} files, {total / 1e6:F0} MB, " +
    $"{Environment.ProcessorCount} cores, median of {runs}\n");
var created = creators.ToDictionary(c => c.Name, _ => new List<Sample>());
for (int run = 0; run < runs; run++)
{
    // One round after another, so that heat or other programs do not hit only one of them.
    foreach ((string name, Action<string> create) in creators)
    {
        string path = Path.Combine(work, name);
        File.Delete(path);
        created[name].Add(Measure(() => create(path)));
    }
}

Console.WriteLine("| Create | Time | MB/s | Cores used | Size |\n| --- | --- | --- | --- | --- |");
foreach ((string name, _) in creators)
{
    long size = new FileInfo(Path.Combine(work, name)).Length;
    Print(name, created[name], $"{size / 1e6:F1} MB ({100.0 * size / total:F1} %)");
}

if (chunksOnly)
{
    return 0;
}

string ours = Path.Combine(work, "Prototype zip level 6.zip");
(string Name, Action<string> Extract)[] extractors =
[
    ("7-Zip zip, 1 thread", target => Extract(Path.Combine(work, "7-Zip zip level 5.zip"), target, 1)),
    ("Prototype zip, 1 thread", target => Extract(ours, target, 1)),
    ("Prototype zip, 4 threads", target => Extract(ours, target, 4)),
    ("Prototype zip, 8 threads", target => Extract(ours, target, 8)),
    ("Prototype zip, engine's choice", target => Extract(ours, target)),
    ("7-Zip, 7z", target => Extract(Path.Combine(work, "7-Zip 7z level 5.7z"), target)),
];
if (prototypeOnly)
{
    extractors = [.. extractors.Where(e => e.Name.StartsWith("Prototype", StringComparison.Ordinal))];
}

var extracted = extractors.ToDictionary(e => e.Name, _ => new List<Sample>());
for (int run = 0; run < runs; run++)
{
    foreach ((string name, Action<string> extract) in extractors)
    {
        string target = Path.Combine(work, "out");
        extracted[name].Add(Measure(() => extract(target)));
        Directory.Delete(target, recursive: true);
    }
}

Console.WriteLine("\n| Extract | Time | MB/s | Cores used |\n| --- | --- | --- | --- |");
foreach ((string name, _) in extractors)
{
    Print(name, extracted[name], null);
}

return 0;

// A parameter makes the engine leave the work to the 7-Zip library.
Action<string> Engine(ArchiveFormat format, CompressionStrength strength, string parameters = "", int? threads = null) => path =>
    Check(library.Create(path, scan.Items, new CreateOptions(format) { Strength = strength, Parameters = parameters, Threads = threads }));

Action<string> Prototype(int level, int chunk = 1 << 20) => path =>
{
    ParallelZipWriter.Create(path, scan.Items, new ParallelZipOptions { Level = level, ChunkBytes = chunk });

    // The engine wrapper opens what it wrote. Do the same, to compare like with like.
    using SevenZipArchive written = library.Open(path);
    if (written.HasErrors || written.Entries.Count != scan.Items.Count)
    {
        throw new InvalidDataException("The prototype wrote a damaged archive.");
    }
};

void Extract(string path, string target, int? threads = null)
{
    using SevenZipArchive archive = library.Open(path);
    Check(archive.Extract(target, new ExtractOptions { Threads = threads }));
}

static void Check(OperationSummary summary)
{
    if (!summary.IsSuccess)
    {
        throw new InvalidDataException($"{summary.Issues.Count} items failed, the first one: {summary.Issues[0]}");
    }
}

static Sample Measure(Action action)
{
    GC.Collect();
    Thread.Sleep(500);
    using Process process = Process.GetCurrentProcess();
    TimeSpan cpu = process.TotalProcessorTime;
    var watch = Stopwatch.StartNew();
    action();
    watch.Stop();
    process.Refresh();
    return new Sample(watch.Elapsed.TotalSeconds, (process.TotalProcessorTime - cpu).TotalSeconds);
}

void Print(string name, List<Sample> samples, string? size)
{
    Sample median = samples.OrderBy(s => s.Seconds).ElementAt(samples.Count / 2);
    Console.WriteLine($"| {name} | {median.Seconds:F2} s ({samples.Min(s => s.Seconds):F2}–{samples.Max(s => s.Seconds):F2}) " +
        $"| {total / 1e6 / median.Seconds:F0} | {median.CpuSeconds / median.Seconds:F1} |{(size is null ? "" : $" {size} |")}");
}

/// <summary>One measured run.</summary>
/// <param name="Seconds">Time on the clock.</param>
/// <param name="CpuSeconds">Processor time of all cores together.</param>
internal readonly record struct Sample(double Seconds, double CpuSeconds);