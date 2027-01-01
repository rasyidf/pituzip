using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.CommandLine;

/// <summary>What a new archive will be.</summary>
/// <param name="Path">Full path.</param>
/// <param name="InnerName">File name without the ending of an encryption around it.</param>
/// <param name="Format">Its format.</param>
/// <param name="Encryption">The encryption around it, or null.</param>
/// <param name="Password">The password, or null.</param>
/// <param name="Settings">How to compress. Has the password only if the format encrypts by itself.</param>
/// <param name="Overwrite">Replace a file that exists.</param>
internal sealed record NewArchive(string Path, string InnerName, IOutputFormat Format, IArchiveEncryption? Encryption, string? Password,
    CompressionSettings Settings, bool Overwrite)
{
    /// <summary>The work for <see cref="Format"/>.</summary>
    public OutputJob Job(SevenZipLibrary library, string path, IReadOnlyList<SourceItem> items, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken) => new(library, path, items, Settings, Overwrite, progress, cancellationToken);
}