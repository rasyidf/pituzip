using PituZip.Engine;

namespace PituZip.Plugins;

/// <summary>How many controls dialogs show.</summary>
public enum ControlLevel
{
    /// <summary>What everyone needs.</summary>
    Simple,

    /// <summary>The usual settings of an archive program.</summary>
    Advanced,

    /// <summary>Everything.</summary>
    Professional,
}

/// <summary>Controls of the New archive dialog that a format makes use of. The others are hidden.</summary>
[Flags]
public enum FormatOptions
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>Hide file names too. Only with a password; see <see cref="IOutputFormat.Encryptions"/>.</summary>
    EncryptNames = 1,

    /// <summary>Compress files together, in blocks of a certain size, and sorted by type.</summary>
    Solid = 2,

    /// <summary>Number of processor threads.</summary>
    Threads = 4,

    /// <summary>Split into parts.</summary>
    Volumes = 8,

    /// <summary>Free text parameters.</summary>
    Parameters = 16,

    /// <summary>Add to an existing archive instead of replacing it. The app does this with the engine, not with the format.</summary>
    Update = 32,

    /// <summary>A comment for the whole archive.</summary>
    Comment = 64,

    /// <summary>A Windows program that unpacks itself.</summary>
    SelfExtracting = 128,
}

/// <summary>Everything a format needs to write one archive.</summary>
/// <param name="Library">The 7-Zip engine.</param>
/// <param name="Path">Full path of the archive. With <see cref="CompressionSettings.VolumeBytes"/>, without the part number.</param>
/// <param name="Items">What to put in it; folders come before their content.</param>
/// <param name="Settings">The user's choices. What the format does not support has its default value.</param>
/// <param name="Overwrite">True if the user agreed to replace an existing file.</param>
/// <param name="Progress">Receives progress; may be called from any thread.</param>
/// <param name="CancellationToken">Stops the run. Leave no partial files behind.</param>
public sealed record OutputJob(SevenZipLibrary Library, string Path, IReadOnlyList<SourceItem> Items, CompressionSettings Settings,
    bool Overwrite, IProgress<OperationProgress>? Progress, CancellationToken CancellationToken);

/// <summary>A format that new archives can have.</summary>
public interface IOutputFormat
{
    /// <summary>Stable id, stored in the user's settings.</summary>
    string Id { get; }

    /// <summary>Name in the format list, such as "zip (opens everywhere)".</summary>
    string Name { get; }

    /// <summary>File extension without the first dot, such as "tar.gz".</summary>
    string Extension { get; }

    /// <summary>The lowest level at which the format is offered.</summary>
    ControlLevel Level => ControlLevel.Simple;

    /// <summary>True if an archive holds exactly one file. Only offered when one file is compressed.</summary>
    bool HoldsOneFile => false;

    /// <summary>True if the app can open the result, which it does once it is written.</summary>
    bool CanOpen => true;

    /// <summary>Controls to show in the dialog.</summary>
    FormatOptions Options => FormatOptions.None;

    /// <summary>True if the compression strength makes a difference.</summary>
    bool Compresses => false;

    /// <summary>Compression methods to choose from, the default first. With fewer than two there is no choice to show.</summary>
    IReadOnlyList<CompressionMethod> Methods => [];

    /// <summary>True if the dictionary size makes a difference with this method.</summary>
    bool UsesDictionary(CompressionMethod method) => false;

    /// <summary>Word sizes to choose from with this method, or none.</summary>
    IReadOnlyList<int> WordSizes(CompressionMethod method) => [];

    /// <summary>Encryption the format has itself, the default first. Empty if its archives cannot have a password.</summary>
    /// <remarks>An <see cref="IArchiveEncryption"/> goes around the finished archive instead, and is not listed here.</remarks>
    IReadOnlyList<EncryptionMethod> Encryptions => [];

    /// <summary>Explains why a password cannot be used, or returns null if it can.</summary>
    string? CheckPassword(string password) => null;

    /// <summary>Estimates the memory needed, or returns null if it is not worth mentioning.</summary>
    MemoryEstimate? EstimateMemory(CompressionSettings settings) => null;

    /// <summary>Writes the archive. Called off the UI thread; blocks until done.</summary>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    OperationSummary Create(OutputJob job);
}