using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Services;

/// <summary>Choices of the create dialog that are kept under a name. Passwords and file names are never part of one.</summary>
/// <param name="Name">Name that the user gave it.</param>
/// <param name="Format">Id of the format. It may belong to a plugin that is gone.</param>
public sealed record CompressPreset(string Name, string Format)
{
    /// <summary>The level it was made at. A lower one would hide some of its choices.</summary>
    public ControlLevel Level { get; init; }

    /// <summary>Compression strength.</summary>
    public CompressionStrength Strength { get; init; } = CompressionStrength.Normal;

    /// <summary>Compression method.</summary>
    public CompressionMethod Method { get; init; }

    /// <summary>Dictionary size, or null for automatic.</summary>
    public int? DictionaryMegabytes { get; init; }

    /// <summary>Word size, or null for automatic.</summary>
    public int? WordSize { get; init; }

    /// <summary>Compress files together.</summary>
    public bool Solid { get; init; } = true;

    /// <summary>Size of solid blocks, or null for automatic.</summary>
    public int? SolidBlockMegabytes { get; init; }

    /// <summary>Put files of the same type next to each other.</summary>
    public bool SortByType { get; init; }

    /// <summary>Number of threads, or null for automatic.</summary>
    public int? Threads { get; init; }

    /// <summary>Size of the parts as the user wrote it, or empty not to split.</summary>
    public string Volumes { get; init; } = string.Empty;

    /// <summary>Id of an encryption of the format, used if a password is entered. Null for the usual one.</summary>
    public string? Encryption { get; init; }

    /// <summary>Id of the encryption around the whole file, used if a password is entered.</summary>
    public string? OuterEncryption { get; init; }

    /// <summary>Hide the file names too, if a password is entered.</summary>
    public bool EncryptNames { get; init; }

    /// <summary>More parameters.</summary>
    public string Parameters { get; init; } = string.Empty;

    /// <summary>Leave out .DS_Store and similar files.</summary>
    public bool SkipSystemFiles { get; init; }

    /// <summary>Test the archive after writing it.</summary>
    public bool TestAfterCreate { get; init; }
}