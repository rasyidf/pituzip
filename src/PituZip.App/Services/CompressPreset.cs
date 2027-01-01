using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Services;

/// <summary>What to add to the name of a new archive.</summary>
public enum NameStamp
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The date, such as 2026-12-31. It sorts by itself.</summary>
    Date,

    /// <summary>The date and the time, such as 2026-12-31 14.30.</summary>
    DateAndTime,
}

/// <summary>Choices of the create dialog that are kept under a name. Passwords and file names are never part of one.</summary>
/// <param name="Name">Name that the user gave it.</param>
/// <param name="Format">Id of the format. It may belong to a plugin that is gone.</param>
public sealed record CompressPreset(string Name, string Format)
{
    /// <summary>The level it was made at. A lower one would hide some of its choices.</summary>
    public ControlLevel Level { get; set; }

    /// <summary>Compression strength.</summary>
    public CompressionStrength Strength { get; set; } = CompressionStrength.Normal;

    /// <summary>Compression method.</summary>
    public CompressionMethod Method { get; set; }

    /// <summary>Dictionary size, or null for automatic.</summary>
    public int? DictionaryMegabytes { get; set; }

    /// <summary>Word size, or null for automatic.</summary>
    public int? WordSize { get; set; }

    /// <summary>Compress files together.</summary>
    public bool Solid { get; set; } = true;

    /// <summary>Size of solid blocks, or null for automatic.</summary>
    public int? SolidBlockMegabytes { get; set; }

    /// <summary>Put files of the same type next to each other.</summary>
    public bool SortByType { get; set; }

    /// <summary>Number of threads, or null for automatic.</summary>
    public int? Threads { get; set; }

    /// <summary>Size of the parts as the user wrote it, or empty not to split.</summary>
    public string Volumes { get; set; } = string.Empty;

    /// <summary>Id of an encryption of the format, used if a password is entered. Null for the usual one.</summary>
    public string? Encryption { get; set; }

    /// <summary>Id of the encryption around the whole file, used if a password is entered.</summary>
    public string? OuterEncryption { get; set; }

    /// <summary>Hide the file names too, if a password is entered.</summary>
    public bool EncryptNames { get; set; }

    /// <summary>More parameters.</summary>
    public string Parameters { get; set; } = string.Empty;

    /// <summary>Leave out .DS_Store and similar files.</summary>
    public bool SkipSystemFiles { get; set; }

    /// <summary>Test the archive after writing it.</summary>
    public bool TestAfterCreate { get; set; }

    /// <summary>What to add to the name.</summary>
    public NameStamp Stamp { get; set; }

    /// <summary>What to do if the archive exists already.</summary>
    public ExistingArchive Existing { get; set; }

    /// <summary>Make a Windows program that unpacks itself.</summary>
    public bool SelfExtracting { get; set; }
}