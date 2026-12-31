using System.IO.Compression;

using PituZip.Engine;

namespace PituZip.App.Models;

/// <summary>All files of one type.</summary>
/// <param name="Name">The extension in capitals, or a name for several types.</param>
/// <param name="Files">Number of files.</param>
/// <param name="Size">Total size in bytes, not compressed.</param>
/// <param name="Packed">Compressed size, or null if it is not known for a type.</param>
public sealed record TypeShare(string Name, int Files, long Size, long? Packed)
{
    /// <summary>Compressed size as a part of the original, from 0 up, or null if it is not known.</summary>
    public double? Rate => Packed is { } packed && Size > 0 ? (double)packed / Size : null;
}

/// <summary>A file with its size.</summary>
/// <param name="Path">Path below what was analyzed.</param>
/// <param name="Size">Size in bytes, not compressed.</param>
public sealed record FileShare(string Path, long Size);

/// <summary>What takes the space in a folder or archive, and how well it compresses.</summary>
/// <param name="Name">What was analyzed.</param>
/// <param name="IsEstimate">The compressed sizes are estimates for a zip file, from samples of the files.</param>
/// <param name="Folders">Number of folders.</param>
/// <param name="Packed">Compressed size of everything, or null if it is not known.</param>
/// <param name="Types">Types of files, the largest total first.</param>
/// <param name="Largest">The largest files.</param>
public sealed record SizeAnalysis(string Name, bool IsEstimate, int Folders, long? Packed, IReadOnlyList<TypeShare> Types, IReadOnlyList<FileShare> Largest)
{
    /// <summary>Types beyond this number are put together as <see cref="OtherName"/>.</summary>
    internal const int MaxTypes = 24;

    /// <summary>Name for the types that are put together.</summary>
    internal static string OtherName => Tr.Get("dialogs.analysis.types.other");

    private static string NoExtension => Tr.Get("dialogs.analysis.types.noExtension");
    private const int MaxLargest = 8;
    private const int SamplesPerType = 64;
    private const int SampleBytes = 128 << 10;

    /// <summary>Number of files.</summary>
    public int Files => Types.Sum(t => t.Files);

    /// <summary>Total size in bytes, not compressed.</summary>
    public long Size => Types.Sum(t => t.Size);

    /// <summary>Compressed size as a part of the original, or null if it is not known.</summary>
    public double? Rate => Packed is { } packed && Size > 0 ? (double)packed / Size : null;

    /// <summary>Counts the items of an open archive. Nothing is unpacked.</summary>
    /// <param name="name">Name to show.</param>
    /// <param name="archive">The open archive.</param>
    /// <param name="nodes">What to count; the root for all of it.</param>
    /// <param name="hasOwnPackedSizes">False if files are compressed together, so that only the total is known.</param>
    public static SizeAnalysis Of(string name, SevenZipArchive archive, IReadOnlyList<ArchiveNode> nodes, bool hasOwnPackedSizes)
    {
        // In a flat list, a folder and something in it can both be selected.
        ArchiveNode[] all = [.. nodes.SelectMany(n => n.SelfAndDescendants()).Distinct()];
        ArchiveNode[] files = [.. all.Where(n => !n.IsDirectory)];
        TypeShare[] types = [.. files.GroupBy(n => TypeOf(n.Name)).Select(g => new TypeShare(g.Key, g.Count(), g.Sum(n => n.Size ?? 0),
            hasOwnPackedSizes ? g.Sum(n => n.Entry?.PackedSize ?? 0) : null))];
        bool isWhole = nodes is [{ Parent: null }];
        return new SizeAnalysis(name, false, all.Count(n => n is { IsDirectory: true, Parent: not null }) - (nodes is [{ IsDirectory: true, Parent: not null }] ? 1 : 0),
            isWhole ? archive.FileSize : hasOwnPackedSizes ? types.Sum(t => t.Packed) : null,
            Shorten(types),
            [.. files.Where(n => n.Size > 0).OrderByDescending(n => n.Size).Take(MaxLargest).Select(n => new FileShare(n.FullPath, n.Size!.Value))]);
    }

    /// <summary>Counts files on disk, and compresses samples of each type to estimate how small a zip file would be.</summary>
    /// <param name="name">Name to show.</param>
    /// <param name="paths">Files and folders. Links and what cannot be read are left out.</param>
    /// <param name="progress">Told how many files were found, without a total, and then how many samples of how many are compressed.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static SizeAnalysis OfDisk(string name, IReadOnlyList<string> paths, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        // The same files give the same estimate.
        var random = new Random(0);
        var groups = new Dictionary<string, Group>();
        var largest = new PriorityQueue<FileShare, long>();
        int folders = 0;
        ulong found = 0;
        string? parent = paths.Count == 1 ? Directory.Exists(paths[0]) ? paths[0] : Path.GetDirectoryName(paths[0]) : Path.GetDirectoryName(paths[0]);

        void Add(FileInfo file)
        {
            long size = file.Length;
            string type = TypeOf(file.Name);
            if (!groups.TryGetValue(type, out Group? group))
            {
                groups.Add(type, group = new Group(type));
            }

            group.Add(file.FullName, size, random);
            if (size > 0)
            {
                largest.Enqueue(new FileShare(Path.GetRelativePath(parent ?? file.FullName, file.FullName), size), size);
                if (largest.Count > MaxLargest)
                {
                    largest.Dequeue();
                }
            }
        }

        // Hidden files count too: they take space, and end up in archives.
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (string path in paths)
        {
            if (!Directory.Exists(path))
            {
                TryAdd(new FileInfo(path));
                continue;
            }

            folders += paths.Count > 1 ? 1 : 0;
            foreach (FileSystemInfo item in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item is FileInfo file)
                {
                    TryAdd(file);
                }
                else
                {
                    folders++;
                }

                // Counting a large folder can take minutes.
                progress?.Report(new OperationProgress(found, 0, item.FullName));
            }
        }

        void TryAdd(FileInfo file)
        {
            found++;
            try
            {
                Add(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Deleted or locked in the meantime.
            }
        }

        // Rare types share their samples, so that a folder with thousands of types does not take longer.
        Group[] sorted = [.. groups.Values.OrderByDescending(g => g.Size)];
        if (sorted.Length > MaxTypes)
        {
            var other = new Group(OtherName);
            foreach (Group group in sorted[(MaxTypes - 1)..])
            {
                other.Merge(group);
            }

            sorted = [.. sorted[..(MaxTypes - 1)], other];
        }

        (Group Group, Sample Sample)[] samples = [.. sorted.SelectMany(g => g.Samples.Select(s => (g, s)))];
        int done = 0;
        Parallel.ForEach(samples, new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Environment.ProcessorCount }, item =>
        {
            double? rate = Compress(item.Sample);
            progress?.Report(new OperationProgress((ulong)Interlocked.Increment(ref done), (ulong)samples.Length, item.Sample.Path));
            if (rate is { } value)
            {
                item.Group.AddRate(value, item.Sample.Size);
            }
        });
        TypeShare[] types = [.. sorted.Select(g => g.ToShare())];
        return new SizeAnalysis(name, true, folders, types.Any(t => t.Size > 0) ? types.Sum(t => t.Packed ?? t.Size) : null, types,
            [.. largest.UnorderedItems.Select(i => i.Element).OrderByDescending(f => f.Size).ThenBy(f => f.Path, StringComparer.Ordinal)]);
    }

    /// <summary>Name of the type of a file.</summary>
    internal static string TypeOf(string name) =>
        Path.GetExtension(name) is { Length: > 1 and <= 12 } extension ? extension[1..].ToUpperInvariant() : NoExtension;

    /// <summary>Sorts by size and puts the rest after the largest types together.</summary>
    internal static IReadOnlyList<TypeShare> Shorten(IEnumerable<TypeShare> types, int max = MaxTypes)
    {
        TypeShare[] sorted = [.. types.OrderByDescending(t => t.Name != OtherName).ThenByDescending(t => t.Size).ThenBy(t => t.Name, StringComparer.Ordinal)];
        if (sorted.Length <= max)
        {
            return sorted;
        }

        TypeShare[] rest = sorted[(max - 1)..];
        return [.. sorted[..(max - 1)], new TypeShare(OtherName, rest.Sum(t => t.Files), rest.Sum(t => t.Size),
            rest.All(t => t.Packed is not null) ? rest.Sum(t => t.Packed) : null)];
    }

    /// <summary>Compresses a piece of a file as zip does. Returns null if it cannot be read.</summary>
    private static double? Compress(Sample sample)
    {
        try
        {
            var buffer = new byte[Math.Min(sample.Size, SampleBytes)];
            using (var file = new FileStream(sample.Path, FileMode.Open, FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete, 1))
            {
                file.Position = (long)((sample.Size - buffer.Length) * sample.Position);
                buffer = buffer[..file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)];
            }

            if (buffer.Length == 0)
            {
                return null;
            }

            var packed = new MemoryStream();
            using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflate.Write(buffer);
            }

            // What does not get smaller is stored as it is.
            return Math.Min(1, (double)packed.Length / buffer.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <param name="Path">Full path.</param>
    /// <param name="Size">Size of the file.</param>
    /// <param name="Position">Where to read, from 0 for the start to 1 for the end.</param>
    private sealed record Sample(string Path, long Size, double Position);

    /// <summary>The files of a type, and some of them to look into. Larger files are more likely to be picked.</summary>
    private sealed class Group(string name)
    {
        // Weighted sampling: the highest u^(1/size) are kept (Efraimidis and Spirakis). Two such sets can be merged.
        private readonly PriorityQueue<Sample, double> _samples = new();
        private int _files;
        private bool _isComplete = true;
        private double _rates;
        private double _weights;

        public long Size { get; private set; }

        public IEnumerable<Sample> Samples => _samples.UnorderedItems.Select(i => i.Element);

        public void Add(string path, long size, Random random)
        {
            _files++;
            Size += size;
            if (size > 0)
            {
                // The logarithm keeps the order, and does not round to 1 for large files.
                Keep(new Sample(path, size, random.NextDouble()), Math.Log(1 - random.NextDouble()) / size);
            }
        }

        public void Merge(Group other)
        {
            _files += other._files;
            Size += other.Size;
            _isComplete &= other._isComplete;
            foreach ((Sample sample, double key) in other._samples.UnorderedItems)
            {
                Keep(sample, key);
            }
        }

        public void AddRate(double rate, long size)
        {
            // Picked files already stand for their size. Only if all are there, each counts by its own.
            double weight = _isComplete ? size : 1;
            lock (_samples)
            {
                _rates += rate * weight;
                _weights += weight;
            }
        }

        public TypeShare ToShare() => new(name, _files, Size, _weights > 0 ? (long)(_rates / _weights * Size) : Size == 0 ? 0 : null);

        private void Keep(Sample sample, double key)
        {
            _samples.Enqueue(sample, key);
            if (_samples.Count > SamplesPerType)
            {
                _samples.Dequeue();
                _isComplete = false;
            }
        }
    }
}