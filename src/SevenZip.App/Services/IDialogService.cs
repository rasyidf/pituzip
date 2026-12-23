using SevenZip.Engine;

namespace SevenZip.App.Services;

/// <summary>What the user chose in the extract dialog.</summary>
/// <param name="Destination">Target folder.</param>
/// <param name="Overwrite">What to do with existing files.</param>
public sealed record ExtractRequest(string Destination, OverwriteMode Overwrite)
{
    /// <summary>Show the folder in the system's file manager when done.</summary>
    public bool OpenFolder { get; init; }
}

/// <summary>What the user chose in the compress dialog.</summary>
/// <param name="Path">The archive to write.</param>
/// <param name="Format">Format name: 7z, zip or tar.</param>
/// <param name="Strength">Compression strength.</param>
/// <param name="Password">Password, or null for none.</param>
/// <param name="EncryptNames">Also hide file names (7z only).</param>
public sealed record CompressRequest(string Path, string Format, CompressionStrength Strength, string? Password, bool EncryptNames)
{
    /// <summary>Compression method.</summary>
    public CompressionMethod Method { get; init; }

    /// <summary>Dictionary size, or null for automatic.</summary>
    public int? DictionaryMegabytes { get; init; }

    /// <summary>Compress files together (7z only).</summary>
    public bool Solid { get; init; } = true;

    /// <summary>Processor threads, or null for automatic.</summary>
    public int? Threads { get; init; }

    /// <summary>Leave out .DS_Store and similar files.</summary>
    public bool SkipSystemFiles { get; init; }

    /// <summary>Test the archive after writing it.</summary>
    public bool TestAfterCreate { get; init; }
}

/// <summary>Questions and messages shown to the user, and hand-overs to the system. Null results mean the user cancelled.</summary>
public interface IDialogService
{
    /// <summary>Asks for an archive file to open.</summary>
    Task<string?> PickArchiveAsync();

    /// <summary>Asks for files to put in an archive. Empty if cancelled.</summary>
    Task<IReadOnlyList<string>> PickFilesAsync();

    /// <summary>Asks for folders to put in an archive. Empty if cancelled.</summary>
    Task<IReadOnlyList<string>> PickFoldersAsync();

    /// <summary>Asks for the settings of a new archive.</summary>
    /// <param name="suggestedPath">Suggested path without an extension.</param>
    /// <param name="itemsText">What will be compressed.</param>
    Task<CompressRequest?> AskCompressAsync(string suggestedPath, string itemsText);

    /// <summary>Shows a file or folder in the system's file manager.</summary>
    Task RevealAsync(string path);

    /// <summary>Opens a folder in the system's file manager.</summary>
    Task OpenFolderAsync(string path);

    /// <summary>Opens a file with the app the system uses for it.</summary>
    Task OpenFileAsync(string path);

    /// <summary>Puts text on the clipboard.</summary>
    Task CopyTextAsync(string text);

    /// <summary>Asks for a new name.</summary>
    Task<string?> AskNameAsync(string currentName);

    /// <summary>Asks to go ahead with something that cannot be undone.</summary>
    Task<bool> ConfirmAsync(string title, string message, string action);

    /// <summary>Asks where and how to extract.</summary>
    Task<ExtractRequest?> AskExtractAsync(string suggestedDestination, string itemsText);

    /// <summary>Asks for the archive password.</summary>
    Task<string?> AskPasswordAsync(string archiveName, bool previousWasWrong);

    /// <summary>Shows a message, with optional detail lines.</summary>
    Task ShowMessageAsync(string title, string message, IReadOnlyList<string>? details = null);
}