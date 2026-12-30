namespace PituZip.Prototypes.ParallelZip;

/// <summary>Settings of the parallel zip writer.</summary>
public sealed record ParallelZipOptions
{
    /// <summary>zlib level, from 1 (fastest) to 9 (smallest).</summary>
    public int Level { get; init; } = 6;

    /// <summary>Files larger than this are cut into pieces of this size, which are compressed at the same time.</summary>
    public int ChunkBytes { get; init; } = 1 << 20;

    /// <summary>Number of threads that compress.</summary>
    public int Threads { get; init; } = Environment.ProcessorCount;
}