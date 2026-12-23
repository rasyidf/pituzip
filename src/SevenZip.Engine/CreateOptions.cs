namespace SevenZip.Engine;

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

/// <summary>Compression methods. Which ones work depends on the format; see <see cref="CreateOptions.MethodsFor"/>.</summary>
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

/// <summary>Settings for a new archive.</summary>
/// <param name="Format">A format with <see cref="ArchiveFormat.CanEdit"/>.</param>
public sealed record CreateOptions(ArchiveFormat Format)
{
    /// <summary>Compression strength. Ignored for tar, which does not compress.</summary>
    public CompressionStrength Strength { get; init; } = CompressionStrength.Normal;

    /// <summary>Password, or null for none. Uses AES-256 for both 7z and zip. Not available for tar.</summary>
    public string? Password { get; init; }

    /// <summary>Also hide file names. Only for 7z, and only with a password.</summary>
    public bool EncryptNames { get; init; }

    /// <summary>Compression method. Ignored for tar and when <see cref="Strength"/> is <see cref="CompressionStrength.Store"/>.</summary>
    public CompressionMethod Method { get; init; }

    /// <summary>
    /// Dictionary size in megabytes, or null for the engine's choice. Larger is smaller but needs more memory, also to
    /// extract. Ignored by methods without one; see <see cref="UsesDictionary"/>.
    /// </summary>
    public int? DictionaryMegabytes { get; init; }

    /// <summary>Compress files together, which is smaller but slower to extract one file from. Only for 7z.</summary>
    public bool Solid { get; init; } = true;

    /// <summary>Number of processor threads, or null for the engine's choice.</summary>
    public int? Threads { get; init; }

    /// <summary>Methods that work with a format, the default first.</summary>
    public static IReadOnlyList<CompressionMethod> MethodsFor(string formatName) => formatName switch
    {
        "7z" => [CompressionMethod.Automatic, CompressionMethod.Lzma2, CompressionMethod.Lzma, CompressionMethod.Ppmd, CompressionMethod.BZip2],
        "zip" => [CompressionMethod.Automatic, CompressionMethod.Deflate, CompressionMethod.Deflate64, CompressionMethod.BZip2, CompressionMethod.Lzma],
        _ => [CompressionMethod.Automatic],
    };

    /// <summary>True if the dictionary size makes a difference.</summary>
    public static bool UsesDictionary(string formatName, CompressionMethod method) =>
        method is CompressionMethod.Lzma or CompressionMethod.Lzma2 || (formatName == "7z" && method == CompressionMethod.Automatic);

    /// <summary>Explains why a format cannot use a password, or returns null if it can.</summary>
    public static string? CheckPassword(string formatName, string password)
    {
        // Limits of the engine's zip encryption.
        const int maxZipLength = 99;
        return formatName switch
        {
            "tar" => "tar archives cannot have a password.",
            "zip" when password.Length > maxZipLength || password.Any(c => c is < ' ' or > '~') =>
                $"zip passwords can only use plain English letters, digits and symbols, up to {maxZipLength} characters.",
            _ => null,
        };
    }
}

/// <summary>Changes to make to an archive in one rewrite.</summary>
public sealed record ArchiveEdit
{
    /// <summary>Files and folders to add. A file replaces an existing file with the same path.</summary>
    public IReadOnlyList<SourceItem> Add { get; init; } = [];

    /// <summary>Items to delete. Folders do not include their content; list that too.</summary>
    public IReadOnlyCollection<ArchiveEntry> Delete { get; init; } = [];

    /// <summary>Items to rename, with their new full path in the archive.</summary>
    public IReadOnlyDictionary<ArchiveEntry, string> Rename { get; init; } = new Dictionary<ArchiveEntry, string>();
}