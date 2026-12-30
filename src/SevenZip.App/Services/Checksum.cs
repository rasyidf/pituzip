using System.Security.Cryptography;

using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Services;

/// <summary>Computes checksums of files.</summary>
public static class Checksum
{
    /// <summary>Reads a file once and returns its checksums as hexadecimal digits, in the order of the algorithms.</summary>
    /// <param name="path">The file.</param>
    /// <param name="algorithms">What to compute.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    public static IReadOnlyList<string> Compute(string path, IReadOnlyList<ChecksumAlgorithm> algorithms,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        HashAlgorithm[] hashes = [.. algorithms.Select(a => a.Create())];
        try
        {
            using FileStream stream = File.OpenRead(path);
            var buffer = new byte[1 << 20];
            ulong completed = 0;
            while (stream.Read(buffer) is > 0 and var read)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Parallel.ForEach(hashes, h => h.TransformBlock(buffer, 0, read, null, 0));
                completed += (ulong)read;
                progress?.Report(new OperationProgress(completed, (ulong)stream.Length, null) { CurrentCompleted = completed, CurrentTotal = (ulong)stream.Length });
            }

            return [.. hashes.Select(h =>
            {
                h.TransformFinalBlock([], 0, 0);
                return Convert.ToHexStringLower(h.Hash!);
            })];
        }
        finally
        {
            Array.ForEach(hashes, h => h.Dispose());
        }
    }
}