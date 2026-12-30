using SevenZip.Engine;

namespace PituZip.Prototypes.ParallelZip;

/// <summary>Deprecated: the engine now extracts zip files on several threads itself. Kept so that older code still runs.</summary>
[Obsolete("Use SevenZipArchive.Extract with ExtractOptions.Threads.")]
public static class ParallelExtractor
{
    /// <summary>Extracts everything into a folder. Existing files are kept and reported.</summary>
    /// <param name="library">The 7-Zip engine.</param>
    /// <param name="path">The zip file.</param>
    /// <param name="destination">Target folder.</param>
    /// <param name="threads">How many files to extract at the same time.</param>
    /// <param name="cancellationToken">Stops the run. Files already finished stay on disk.</param>
    public static OperationSummary Extract(SevenZipLibrary library, string path, string destination, int threads,
        CancellationToken cancellationToken = default)
    {
        Console.Error.WriteLine("warning: ParallelExtractor is deprecated. Use SevenZipArchive.Extract with ExtractOptions.Threads.");
        using SevenZipArchive archive = library.Open(path, cancellationToken: cancellationToken);
        return archive.Extract(destination, new ExtractOptions { Threads = threads }, cancellationToken: cancellationToken);
    }
}