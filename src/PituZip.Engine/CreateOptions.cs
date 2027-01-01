namespace PituZip.Engine;

/// <summary>How hard to compress. The values are 7-Zip's own levels.</summary>
public enum CompressionStrength
{
    /// <summary>No compression.</summary>
    Store = 0,

    /// <summary>Fastest.</summary>
    Fastest = 1,

    /// <summary>Fast.</summary>
    Fast = 3,

    /// <summary>The default balance.</summary>
    Normal = 5,

    /// <summary>Smaller and slower.</summary>
    Maximum = 7,

    /// <summary>Smallest; needs the most time and memory.</summary>
    Ultra = 9,
}

/// <summary>Compression methods. Which ones work depends on the format; see <see cref="FormatProfile.Methods"/>.</summary>
public enum CompressionMethod
{
    /// <summary>The engine's choice: LZMA2 for 7z and Deflate for zip.</summary>
    Automatic,

    /// <summary>LZMA2: strong, and uses several processor cores.</summary>
    Lzma2,

    /// <summary>LZMA: strong, mostly single-core.</summary>
    Lzma,

    /// <summary>PPMd: very good for plain text.</summary>
    Ppmd,

    /// <summary>BZip2.</summary>
    BZip2,

    /// <summary>Deflate: what every zip program understands.</summary>
    Deflate,

    /// <summary>Deflate64: slightly smaller than Deflate, less widely supported.</summary>
    Deflate64,
}

/// <summary>A kind of encryption that a format has itself.</summary>
/// <param name="Id">Stable id; for formats of the engine, the engine's name for it.</param>
/// <param name="Name">Name for display.</param>
public sealed record EncryptionMethod(string Id, string Name);

/// <summary>Compression choices that do not depend on the format. Formats ignore what they have no use for.</summary>
public record CompressionSettings
{
    /// <summary>Compression strength. Ignored for tar and wim, which do not compress.</summary>
    public CompressionStrength Strength { get; init; } = CompressionStrength.Normal;

    /// <summary>Password, or null for none. Only for 7z and zip.</summary>
    public string? Password { get; init; }

    /// <summary>Also hide file names. Only for 7z, and only with a password.</summary>
    public bool EncryptNames { get; init; }

    /// <summary>Id of the encryption, or null for the format's default. See <see cref="FormatProfile.Encryptions"/>.</summary>
    public string? Encryption { get; init; }

    /// <summary>Compression method. Ignored for tar and when <see cref="Strength"/> is <see cref="CompressionStrength.Store"/>.</summary>
    public CompressionMethod Method { get; init; }

    /// <summary>
    /// Dictionary size in megabytes, or null for the engine's choice. Larger is smaller but needs more memory, also to
    /// extract. Ignored by methods without one; see <see cref="FormatProfile.UsesDictionary"/>.
    /// </summary>
    public int? DictionaryMegabytes { get; init; }

    /// <summary>
    /// Word size (fast bytes), or the model order for PPMd. Null for the engine's choice. See <see cref="FormatProfile.WordSizes"/>.
    /// </summary>
    public int? WordSize { get; init; }

    /// <summary>Compress files together, which is smaller but slower to extract one file from. Only for 7z.</summary>
    public bool Solid { get; init; } = true;

    /// <summary>How much data to compress together, in megabytes, or null for the engine's choice. Only for solid 7z archives.</summary>
    public int? SolidBlockMegabytes { get; init; }

    /// <summary>
    /// Put files of the same type next to each other. Often smaller if there are several versions of the same files, but
    /// sometimes larger. Only for solid 7z archives.
    /// </summary>
    public bool SortByType { get; init; }

    /// <summary>Number of processor threads, or null for the engine's choice.</summary>
    public int? Threads { get; init; }

    /// <summary>Cuts the archive into numbered files (.001, .002, …) of this many bytes. Null for a single file.</summary>
    public long? VolumeBytes { get; init; }

    /// <summary>
    /// More engine parameters, separated by spaces, as in 7-Zip's own Parameters box: "fb=64 mc=1000". They are applied last.
    /// </summary>
    public string Parameters { get; init; } = string.Empty;

    /// <summary>Comment of the archive, or null for none. Only for zip; see <see cref="ZipComment"/>.</summary>
    public string? Comment { get; init; }

    /// <summary>Makes a Windows program that unpacks itself. Only for 7z, and not together with parts; see <see cref="SelfExtractor"/>.</summary>
    public bool SelfExtracting { get; init; }
}

/// <summary>Settings for a new archive.</summary>
public sealed record CreateOptions : CompressionSettings
{
    /// <summary>Starts with the defaults.</summary>
    /// <param name="format">A format with <see cref="ArchiveFormat.CanWrite"/>.</param>
    public CreateOptions(ArchiveFormat format) => Format = format;

    /// <summary>Uses existing settings for a format.</summary>
    /// <param name="format">A format with <see cref="ArchiveFormat.CanWrite"/>.</param>
    /// <param name="settings">The settings.</param>
    public CreateOptions(ArchiveFormat format, CompressionSettings settings) : base(settings) => Format = format;

    /// <summary>The format to write.</summary>
    public ArchiveFormat Format { get; init; }

    /// <summary>Explains what is wrong with the text of <see cref="CompressionSettings.Parameters"/>, or returns null if it can be read.</summary>
    /// <remarks>Whether the engine knows a parameter only shows when the archive is created.</remarks>
    public static string? CheckParameters(string parameters) =>
        SplitParameters(parameters).FirstOrDefault(p => p.Length == 0 || !char.IsAsciiLetterOrDigit(p[0])) is { } wrong
            ? Tr.Get("errors.engine.notAParameter", wrong)
            : null;

    internal static string[] SplitParameters(string parameters) =>
        parameters.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>Changes to make to an archive in one rewrite.</summary>
public sealed record ArchiveEdit
{
    /// <summary>Files and folders to add. A file replaces an existing file with the same path.</summary>
    public IReadOnlyList<SourceItem> Add { get; init; } = [];

    /// <summary>Leave out files of <see cref="Add"/> that are not newer than the ones in the archive.</summary>
    public bool OnlyNewer { get; init; }

    /// <summary>
    /// How to compress added files, or null for the engine's defaults. The archive keeps its own password. A comment replaces the
    /// one in the archive.
    /// </summary>
    public CompressionSettings? Settings { get; init; }

    /// <summary>Items to delete. Folders do not include their content; list that too.</summary>
    public IReadOnlyCollection<ArchiveEntry> Delete { get; init; } = [];

    /// <summary>Items to rename, with their new full path in the archive.</summary>
    public IReadOnlyDictionary<ArchiveEntry, string> Rename { get; init; } = new Dictionary<ArchiveEntry, string>();
}