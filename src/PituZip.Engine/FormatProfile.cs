namespace PituZip.Engine;

/// <summary>What a format that this library writes can do. Everything that differs between those formats is here.</summary>
public sealed class FormatProfile
{
    private static readonly int[] PpmdOrders = [2, 4, 6, 8, 12, 16, 24, 32];
    private static readonly int[] LzmaWords = [8, 12, 16, 24, 32, 48, 64, 96, 128, 192, 256, 273];
    private static readonly int[] DeflateWords = [8, 12, 16, 24, 32, 48, 64, 96, 128, 192, 256];

    private static readonly EncryptionMethod Aes256 = new("AES256", Tr.Get("encryption.aes256"));
    private static readonly EncryptionMethod ZipCrypto = new("ZipCrypto", Tr.Get("encryption.zipCrypto"));

    private FormatProfile(string engineName) => EngineName = engineName;

    /// <summary>All formats that can be written.</summary>
    public static IReadOnlyList<FormatProfile> All { get; } =
    [
        new("7z")
        {
            Methods = [CompressionMethod.Automatic, CompressionMethod.Lzma2, CompressionMethod.Lzma, CompressionMethod.Ppmd, CompressionMethod.BZip2],
            AutomaticMethod = CompressionMethod.Lzma2,
            CanEdit = true,
            SupportsSolid = true,
            CanSelfExtract = true,
            CanHoldLinks = true,
            Encryptions = [Aes256],
            MethodProperty = "0",
            EncryptionProperty = settings => ("he", settings.EncryptNames),
        },
        new("zip")
        {
            Methods = [CompressionMethod.Automatic, CompressionMethod.Deflate, CompressionMethod.Deflate64, CompressionMethod.BZip2, CompressionMethod.Lzma],
            AutomaticMethod = CompressionMethod.Deflate,
            CanEdit = true,
            CanHaveComment = true,
            CanHoldLinks = true,
            Encryptions = [Aes256, ZipCrypto],
            PasswordRule = CheckZipPassword,
            EncryptionProperty = settings => ("em", settings.Encryption ?? Aes256.Id),
        },
        new("tar") { Compresses = false, CanEdit = true, CanBeEmpty = false, CanHoldLinks = true },
        new("gzip") { AutomaticMethod = CompressionMethod.Deflate, HoldsOneFile = true },
        new("bzip2") { AutomaticMethod = CompressionMethod.BZip2, HoldsOneFile = true },
        new("xz") { AutomaticMethod = CompressionMethod.Lzma2, HoldsOneFile = true },
        new("wim") { Compresses = false },
    ];

    /// <summary>The engine's name for the format, such as "7z".</summary>
    public string EngineName { get; }

    /// <summary>Methods that work with the format, the default first.</summary>
    public IReadOnlyList<CompressionMethod> Methods { get; private init; } = [CompressionMethod.Automatic];

    /// <summary>False for formats that only bundle files.</summary>
    public bool Compresses { get; private init; } = true;

    /// <summary>True for formats that compress one file and cannot hold more.</summary>
    public bool HoldsOneFile { get; private init; }

    /// <summary>True if this library can change the files of an existing archive.</summary>
    public bool CanEdit { get; private init; }

    /// <summary>True if files can be compressed together in solid blocks.</summary>
    public bool SupportsSolid { get; private init; }

    /// <summary>True if this library can write a comment into archives of this format.</summary>
    public bool CanHaveComment { get; private init; }

    /// <summary>True if there is a program that unpacks archives of this format behind it.</summary>
    public bool CanSelfExtract { get; private init; }

    /// <summary>True if archives of this format can have symbolic links.</summary>
    public bool CanHoldLinks { get; private init; }

    /// <summary>Encryption the format has, the default first. Empty if it cannot have a password.</summary>
    public IReadOnlyList<EncryptionMethod> Encryptions { get; private init; } = [];

    /// <summary>What <see cref="CompressionMethod.Automatic"/> stands for.</summary>
    private CompressionMethod AutomaticMethod { get; init; }

    /// <summary>Explains why a password is not accepted, or returns null. Null if every password is.</summary>
    private Func<string, string?>? PasswordRule { get; init; }

    /// <summary>False if the engine cannot open an archive of this format without items.</summary>
    internal bool CanBeEmpty { get; private init; } = true;

    /// <summary>Name of the engine property that selects the method.</summary>
    internal string MethodProperty { get; private init; } = "m";

    /// <summary>The engine property for an archive with a password. Null if the format has no encryption.</summary>
    internal Func<CompressionSettings, (string Name, object Value)>? EncryptionProperty { get; private init; }

    /// <summary>The profile of a format, or null if it cannot be written.</summary>
    /// <param name="engineName">The engine's name for the format.</param>
    public static FormatProfile? Find(string engineName) => All.FirstOrDefault(p => p.EngineName == engineName);

    /// <summary>True if the dictionary size makes a difference.</summary>
    public bool UsesDictionary(CompressionMethod method) => Resolve(method) is CompressionMethod.Lzma or CompressionMethod.Lzma2;

    /// <summary>Useful word sizes for a method, or none if it has no such setting.</summary>
    public IReadOnlyList<int> WordSizes(CompressionMethod method) => Resolve(method) switch
    {
        CompressionMethod.Ppmd => PpmdOrders,
        CompressionMethod.Lzma or CompressionMethod.Lzma2 => LzmaWords,
        CompressionMethod.Deflate or CompressionMethod.Deflate64 => DeflateWords,
        _ => [],
    };

    /// <summary>
    /// How much data one encoder takes at a time, in megabytes, or null for the engine's choice. That is 128 MB at Normal, which
    /// leaves most cores without work: a file of 100 MB would use two. Blocks as large as the dictionary make the archive 1 to 5 %
    /// larger, and smaller blocks a lot more. The stronger levels are for the smallest size, and keep the engine's choice.
    /// </summary>
    internal int? BlockMegabytes(CompressionSettings settings)
    {
        // The engine gives each encoder two threads, so with fewer than four there is only one.
        bool hasSeveralEncoders = (settings.Threads ?? Environment.ProcessorCount) >= 4;
        return hasSeveralEncoders && Resolve(settings.Method) == CompressionMethod.Lzma2
            && settings is { Strength: CompressionStrength.Normal, DictionaryMegabytes: null, Parameters: "" } ? 32 : null;
    }

    /// <summary>Explains why the format cannot use a password, or returns null if it can.</summary>
    public string? CheckPassword(string password) =>
        Encryptions.Count == 0 ? Tr.Get("errors.engine.noPasswords", EngineName) : PasswordRule?.Invoke(password);

    private static string? CheckZipPassword(string password)
    {
        // Limits of the engine's zip encryption.
        const int maxLength = 99;
        return password.Length > maxLength || password.Any(c => c is < ' ' or > '~')
            ? Tr.Get("errors.engine.zipPassword", maxLength)
            : null;
    }

    private CompressionMethod Resolve(CompressionMethod method) => method == CompressionMethod.Automatic ? AutomaticMethod : method;
}