using PituZip.Engine;
using PituZip.Plugins;

using ZstdSharp;
using ZstdSharp.Unsafe;

namespace PituZip.Modules.Formats;

/// <summary>One file compressed with Zstandard. The 7-Zip engine reads this format, but cannot write it.</summary>
/// <param name="name">Name for display.</param>
internal sealed class ZstdFormat(string name) : IOutputFormat
{
    private const int BufferSize = 1 << 20;

    public string Id => Extension;

    public string Name => name;

    public string Extension => "zst";

    public ControlLevel Level => ControlLevel.Advanced;

    public bool HoldsOneFile => true;

    public FormatOptions Options => FormatOptions.Threads;

    public bool Compresses => true;

    // Measured with 8 threads and 444 MB of programs. More threads need more in the same measure.
    public MemoryEstimate? EstimateMemory(CompressionSettings settings)
    {
        long megabytes = LevelOf(settings.Strength) switch { <= 1 => 6, <= 3 => 18, <= 9 => 43, <= 17 => 110, _ => 144 };
        return new MemoryEstimate((megabytes * ThreadsOf(settings) + 16) << 20, 10 << 20);
    }

    public OperationSummary Create(OutputJob job)
    {
        if (job.Items is not [{ IsDirectory: false } item])
        {
            throw new SevenZipException(Tr.Get("errors.engine.oneFileOnly", Extension));
        }

        string target = Path.GetFullPath(job.Path);
        if (!job.Overwrite && Path.Exists(target))
        {
            throw new IOException(Tr.Get("errors.engine.alreadyExists", target));
        }

        string temporary = Path.Combine(Path.GetDirectoryName(target)!, $".{Guid.NewGuid():N}.7zpart.zst");
        try
        {
            using (var source = new FileStream(item.DiskPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0))
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                Compress(source, output, item.ArchivePath, job);
            }

            File.Move(temporary, target, job.Overwrite);
            return new OperationSummary(1, []);
        }
        catch (ZstdException e)
        {
            throw new SevenZipException($"Zstandard: {e.Message}");
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void Compress(FileStream source, FileStream output, string path, OutputJob job)
    {
        job.CancellationToken.ThrowIfCancellationRequested();
        long total = source.Length;
        using var compressor = new Compressor(LevelOf(job.Settings.Strength));
        compressor.SetParameter(ZSTD_cParameter.ZSTD_c_checksumFlag, 1);
        compressor.SetParameter(ZSTD_cParameter.ZSTD_c_nbWorkers, ThreadsOf(job.Settings));

        // Other programs can show the unpacked size then.
        compressor.SetPledgedSrcSize((ulong)total);

        // Closed only after success: closing ends the data, which fails if some is missing, and would hide why the run stopped.
        var compressed = new CompressionStream(output, compressor, 0, preserveCompressor: true, leaveOpen: true);
        byte[] buffer = new byte[BufferSize];
        long done = 0;
        int read;
        while ((read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, total - done))) > 0)
        {
            job.CancellationToken.ThrowIfCancellationRequested();
            compressed.Write(buffer, 0, read);
            done += read;
            job.Progress?.Report(new OperationProgress((ulong)done, (ulong)total, path) { CurrentCompleted = (ulong)done, CurrentTotal = (ulong)total });
        }

        compressed.Dispose();
    }

    private static int ThreadsOf(CompressionSettings settings) => Math.Max(1, settings.Threads ?? Environment.ProcessorCount);

    /// <summary>
    /// The level of Zstandard, from a measurement. Those from 10 to 16 took up to seven times as long as 9 for 5 % less. Those above
    /// 19 need much more memory, also to unpack.
    /// </summary>
    private static int LevelOf(CompressionStrength strength) => strength switch
    {
        CompressionStrength.Store or CompressionStrength.Fastest => 1,
        CompressionStrength.Fast => 3,
        CompressionStrength.Normal => 9,
        CompressionStrength.Maximum => 17,
        _ => 19,
    };
}