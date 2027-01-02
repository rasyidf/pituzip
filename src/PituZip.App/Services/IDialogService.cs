using PituZip.App.Models;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Services;

/// <summary>What the user chose in the extract dialog.</summary>
/// <param name="Destination">Target folder.</param>
/// <param name="Overwrite">What to do with existing files.</param>
public sealed record ExtractRequest(string Destination, OverwriteMode Overwrite)
{
    /// <summary>Show the folder in the system's file manager when done.</summary>
    public bool OpenFolder { get; init; }

    /// <summary>Whether the archive goes to the trash, which only happens if everything in it was extracted.</summary>
    public TrashMode TrashArchive { get; init; }

    /// <summary>Which folders to create.</summary>
    public PathMode Paths { get; init; }

    /// <summary>Leave out a top folder that has the same name as the destination.</summary>
    public bool AvoidDuplicateRoot { get; init; }

    /// <summary>Password, if it was entered already.</summary>
    public string? Password { get; init; }

    /// <summary>Name patterns of what to extract; empty for everything. See <see cref="NameFilter"/>.</summary>
    public string Include { get; init; } = string.Empty;

    /// <summary>Name patterns of what to leave out.</summary>
    public string Exclude { get; init; } = string.Empty;
}

/// <summary>What to do if the archive to create exists already.</summary>
public enum ExistingArchive
{
    /// <summary>Replace the whole archive.</summary>
    Replace,

    /// <summary>Keep it, and add the files. Those with the same name are replaced.</summary>
    AddAndReplace,

    /// <summary>Keep it, and add files that are missing or newer.</summary>
    AddNewer,
}

/// <summary>What the user chose in the compress dialog.</summary>
public sealed record CompressRequest : CompressionSettings
{
    /// <summary>Creates a request with the main choices.</summary>
    /// <param name="path">The archive to write.</param>
    /// <param name="format">Id of the format.</param>
    /// <param name="strength">Compression strength.</param>
    /// <param name="password">Password, or null for none.</param>
    /// <param name="encryptNames">Also hide file names (7z only).</param>
    public CompressRequest(string path, string format, CompressionStrength strength, string? password, bool encryptNames)
    {
        Path = path;
        Format = format;
        Strength = strength;
        Password = password;
        EncryptNames = encryptNames;
    }

    /// <summary>The archive to write. For a split archive, without the part number.</summary>
    public string Path { get; init; }

    /// <summary>Id of the format.</summary>
    public string Format { get; init; }

    /// <summary>
    /// Id of the <see cref="IArchiveEncryption"/> that goes around the finished archive, or null for none. It uses the password
    /// instead of the format, and adds its extension to <see cref="Path"/>.
    /// </summary>
    public string? OuterEncryption { get; init; }

    /// <summary>Leave out .DS_Store and similar files.</summary>
    public bool SkipSystemFiles { get; init; }

    /// <summary>Test the archive after writing it.</summary>
    public bool TestAfterCreate { get; init; }

    /// <summary>What to do if the archive exists already.</summary>
    public ExistingArchive Existing { get; init; }

    /// <summary>Move what was compressed or converted to the trash, but only if the new archive has everything and passes a test.</summary>
    public bool DeleteOriginals { get; init; }

    /// <summary>Ask about that when the new archive is done. Has no effect with <see cref="DeleteOriginals"/>.</summary>
    public bool AskAboutOriginals { get; init; }

    /// <summary>Show the new archive in the system's file manager when done.</summary>
    public bool ShowWhenDone { get; init; }
}

/// <summary>The pages of the settings.</summary>
public enum SettingsPage
{
    /// <summary>Start, dialogs and progress.</summary>
    General,

    /// <summary>Theme and language.</summary>
    Appearance,

    /// <summary>What the explorer shows.</summary>
    Explorer,

    /// <summary>Choices for new archives, and presets.</summary>
    Create,

    /// <summary>Choices for extracting.</summary>
    Extract,

    /// <summary>Saved passwords.</summary>
    Passwords,

    /// <summary>File types, file manager and menu bar.</summary>
    Integration,

    /// <summary>The installed plugins.</summary>
    Plugins,

    /// <summary>Version, licences and data.</summary>
    About,
}

/// <summary>The answer to the question for a password.</summary>
/// <param name="Password">The password.</param>
/// <param name="RememberFor">Names of the archives to save it for, or null to not save it.</param>
public sealed record PasswordAnswer(string Password, string? RememberFor)
{
    /// <summary>Leaves out the password, so that it cannot end up in a log.</summary>
    public override string ToString() => $"password for {RememberFor ?? "one use"}";
}

/// <summary>The answer to a question about an existing file.</summary>
/// <param name="Mode">What to do.</param>
/// <param name="ForAll">Do the same with all other files.</param>
public sealed record OverwriteAnswer(OverwriteMode Mode, bool ForAll);

/// <summary>Questions and messages shown to the user, and hand-overs to the system. Null results mean the user cancelled.</summary>
public interface IDialogService
{
    /// <summary>Asks for an archive file to open.</summary>
    Task<string?> PickArchiveAsync();

    /// <summary>Asks for a link to an archive.</summary>
    Task<string?> AskLinkAsync();

    /// <summary>Asks for files to put in an archive. Empty if cancelled.</summary>
    Task<IReadOnlyList<string>> PickFilesAsync();

    /// <summary>Asks for folders to put in an archive. Empty if cancelled.</summary>
    Task<IReadOnlyList<string>> PickFoldersAsync();

    /// <summary>Asks for the settings of a new archive.</summary>
    /// <param name="suggestedPath">Suggested path without an extension.</param>
    /// <param name="itemsText">What will be compressed.</param>
    /// <param name="singleFile">The path of the file if it is just one, for formats that hold one file.</param>
    /// <param name="preset">The choices to start with, or null for the remembered ones.</param>
    Task<CompressRequest?> AskCompressAsync(string suggestedPath, string itemsText, string? singleFile, CompressPreset? preset = null);

    /// <summary>
    /// Asks for the settings to convert archives. For several, only the format of <see cref="CompressRequest.Path"/> counts, and
    /// each new one goes beside the old one.
    /// </summary>
    /// <param name="archives">The archives, outside of any split parts but the first.</param>
    /// <param name="suggestedPath">For one archive, the suggested path without an extension.</param>
    Task<CompressRequest?> AskConvertAsync(IReadOnlyList<string> archives, string suggestedPath);

    /// <summary>Asks for the comment of an archive. An empty one removes it.</summary>
    /// <param name="current">The comment it has.</param>
    Task<string?> AskCommentAsync(string current);

    /// <summary>Moves files and folders to the trash. Returns what went wrong, or null if all of them are there.</summary>
    Task<string?> MoveToTrashAsync(IReadOnlyList<string> paths);

    /// <summary>Shows a file or folder in the system's file manager.</summary>
    Task RevealAsync(string path);

    /// <summary>Opens a folder in the system's file manager.</summary>
    Task OpenFolderAsync(string path);

    /// <summary>Opens a file with the app the system uses for it.</summary>
    Task OpenFileAsync(string path);

    /// <summary>Puts text on the clipboard.</summary>
    Task CopyTextAsync(string text);

    /// <summary>Puts files and folders on the clipboard, as the file manager does.</summary>
    Task CopyFilesAsync(IReadOnlyList<string> paths);

    /// <summary>The files and folders on the clipboard, or none.</summary>
    Task<IReadOnlyList<string>> GetCopiedFilesAsync();

    /// <summary>Opens a file with another app than usual.</summary>
    /// <param name="path">The file.</param>
    /// <param name="app">The app, or null to let the user choose one.</param>
    Task OpenFileWithAsync(string path, SystemApp? app);

    /// <summary>Shows files in a window of this app. Returns what the user wants to open with an app, or null for nothing.</summary>
    Task<PreviewAnswer?> ShowPreviewAsync(PreviewSession session);

    /// <summary>Shows everything about an item, an archive or a selection.</summary>
    Task ShowPropertiesAsync(ItemProperties properties);

    /// <summary>Shows the checksums of a file, to copy them or to compare them with a published one.</summary>
    /// <param name="title">Title of the window.</param>
    /// <param name="checksums">The checksums.</param>
    Task ShowChecksumsAsync(string title, ChecksumTable checksums);

    /// <summary>Shows what takes the space in a folder or archive.</summary>
    Task ShowAnalysisAsync(SizeAnalysis analysis);

    /// <summary>Asks for a new name.</summary>
    Task<string?> AskNameAsync(string currentName);

    /// <summary>Asks to go ahead with something that cannot be undone.</summary>
    Task<bool> ConfirmAsync(string title, string message, string action, bool isDestructive = false);

    /// <summary>Asks where and how to extract.</summary>
    /// <param name="suggestedDestination">Suggested folder.</param>
    /// <param name="itemsText">What will be extracted.</param>
    /// <param name="needsPassword">True if a password will be needed that is not known yet.</param>
    /// <param name="fromLink">True if the archive is on a server, so it cannot go to the trash.</param>
    Task<ExtractRequest?> AskExtractAsync(string suggestedDestination, string itemsText, bool needsPassword, bool fromLink = false);

    /// <summary>Asks what to do with a file that already exists. Null stops extracting.</summary>
    Task<OverwriteAnswer?> AskOverwriteAsync(OverwriteQuestion question);

    /// <summary>Shows the settings.</summary>
    /// <param name="page">The page to start on.</param>
    Task ShowSettingsAsync(SettingsPage page);

    /// <summary>Asks for the archive password.</summary>
    /// <param name="archiveName">File name of the archive.</param>
    /// <param name="previousWasWrong">True after a password that did not work.</param>
    /// <param name="canRemember">Offer to save it.</param>
    Task<PasswordAnswer?> AskPasswordAsync(string archiveName, bool previousWasWrong, bool canRemember);

    /// <summary>Shows a message, with optional detail lines.</summary>
    Task ShowMessageAsync(string title, string message, IReadOnlyList<string>? details = null);

    /// <summary>Shows problems with a damaged archive, and offers to save the files in it that are whole.</summary>
    /// <param name="title">Title of the window.</param>
    /// <param name="message">What happened.</param>
    /// <param name="details">The problems.</param>
    /// <returns>True if the user wants that.</returns>
    Task<bool> ShowDamageAsync(string title, string message, IReadOnlyList<string> details);
}