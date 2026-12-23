using System.Security.Cryptography;

using SevenZip.Engine;

namespace SevenZip.App.Services;

/// <summary>Computes checksums of files.</summary>
public static class Checksum
{
    /// <summary>Returns the SHA-256 checksum of a file as lower-case hexadecimal digits.</summary>
    /// <param name="path">The file.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    public static string Sha256(string path, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        using FileStream stream = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        ulong completed = 0;
        while (stream.Read(buffer) is > 0 and var read)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
            completed += (ulong)read;
            progress?.Report(new OperationProgress(completed, (ulong)stream.Length, null));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}