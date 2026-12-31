namespace PituZip.Engine;

/// <summary>What to do when a file to extract already exists.</summary>
public enum OverwriteMode
{
    /// <summary>Keep the existing file and report the item as <see cref="EntryStatus.AlreadyExists"/>.</summary>
    Skip,

    /// <summary>Replace the existing file once the new one is fully extracted.</summary>
    Overwrite,

    /// <summary>Keep both: extract to a free name such as "file (1).txt".</summary>
    Rename,

    /// <summary>Keep both: give the existing file a free name, and extract under the original one.</summary>
    RenameExisting,

    /// <summary>Ask for each file, through <see cref="ExtractOptions.Ask"/>.</summary>
    Ask,
}

/// <summary>Which folders of the archive are created when extracting.</summary>
public enum PathMode
{
    /// <summary>All of them.</summary>
    Full,

    /// <summary>Those below <see cref="ExtractOptions.BaseFolder"/>.</summary>
    Relative,

    /// <summary>None: all files go straight into the destination.</summary>
    None,
}

/// <summary>A file to extract that already exists.</summary>
/// <param name="Path">The existing file.</param>
/// <param name="Entry">The archive item that would take its place.</param>
public sealed record OverwriteQuestion(string Path, ArchiveEntry Entry);

/// <summary>How to extract.</summary>
public sealed record ExtractOptions
{
    /// <summary>What to do with existing files.</summary>
    public OverwriteMode Overwrite { get; init; }

    /// <summary>
    /// Answers <see cref="OverwriteMode.Ask"/> with any other mode, or null to stop. Called on an engine thread, which waits for it.
    /// Without it, existing files are kept.
    /// </summary>
    public Func<OverwriteQuestion, OverwriteMode?>? Ask { get; init; }

    /// <summary>Which folders to create.</summary>
    public PathMode Paths { get; init; }

    /// <summary>For <see cref="PathMode.Relative"/>: the folder in the archive whose content goes into the destination.</summary>
    public string BaseFolder { get; init; } = string.Empty;

    /// <summary>
    /// Leaves out the archive's top folder if everything is in it and it has the same name as the destination, so that
    /// "photos" does not end up in "photos/photos". Only for <see cref="PathMode.Full"/>.
    /// </summary>
    public bool AvoidDuplicateRoot { get; init; }

    /// <summary>
    /// How many files of a zip archive to extract at the same time, or null for the engine's choice. Fewer are used if the
    /// result would depend on the order, or if the compression method may need a lot of memory. Other formats ignore it.
    /// </summary>
    public int? Threads { get; init; }
}

/// <summary>Why an item was not extracted, or did not pass the test.</summary>
public enum EntryStatus
{
    /// <summary>The compression or encryption method is not supported.</summary>
    UnsupportedMethod = 1,

    /// <summary>The packed data is damaged.</summary>
    DataError = 2,

    /// <summary>The unpacked data does not match its checksum.</summary>
    CrcError = 3,

    /// <summary>The data is not available, for example because a volume is missing.</summary>
    Unavailable = 4,

    /// <summary>The archive ends too early.</summary>
    UnexpectedEnd = 5,

    /// <summary>There is extra data after the end of the packed data.</summary>
    DataAfterEnd = 6,

    /// <summary>The data is not an archive.</summary>
    NotArchive = 7,

    /// <summary>The archive headers are damaged.</summary>
    HeadersError = 8,

    /// <summary>The password is wrong. For 7z, damaged encrypted data looks the same and is reported so too.</summary>
    WrongPassword = 9,

    /// <summary>The engine reported a result this version does not know.</summary>
    UnknownError = 99,

    /// <summary>The path would escape the destination folder or is not valid on this system.</summary>
    UnsafePath = 100,

    /// <summary>A hard link, a symbolic link that leads out of the destination, or one that the disk or the format cannot hold.</summary>
    LinkSkipped = 101,

    /// <summary>Alternate streams and delete markers are not extracted.</summary>
    SpecialItemSkipped = 102,

    /// <summary>The name is taken: by a file that is kept, or by an archive item that cannot be replaced.</summary>
    AlreadyExists = 103,

    /// <summary>The file or folder could not be written.</summary>
    WriteError = 104,

    /// <summary>The file or folder on disk could not be read.</summary>
    ReadError = 105,
}

/// <summary>An item that was not extracted or added, or did not pass the test.</summary>
/// <param name="Path">Path in the archive, or on disk if the item never got into one.</param>
/// <param name="Status">The reason.</param>
/// <param name="Message">Extra detail, when there is any.</param>
/// <param name="Entry">The archive item, when extracting or testing.</param>
public sealed record EntryIssue(string Path, EntryStatus Status, string? Message = null, ArchiveEntry? Entry = null)
{
    /// <summary>The path and the reason, for the user.</summary>
    public string Describe()
    {
        string reason = Status switch
        {
            EntryStatus.UnsupportedMethod => Tr.Get("errors.items.unsupportedMethod"),
            EntryStatus.DataError or EntryStatus.CrcError or EntryStatus.HeadersError => Tr.Get("errors.items.damagedData"),
            EntryStatus.UnexpectedEnd => Tr.Get("errors.items.unexpectedEnd"),
            EntryStatus.Unavailable => Tr.Get("errors.items.unavailable"),
            EntryStatus.WrongPassword => Tr.Get("errors.items.wrongPassword"),
            EntryStatus.UnsafePath => Tr.Get("errors.items.unsafePath"),
            EntryStatus.LinkSkipped => Tr.Get("errors.items.link"),
            EntryStatus.SpecialItemSkipped => Tr.Get("errors.items.special"),
            EntryStatus.AlreadyExists => Tr.Get("errors.items.exists"),
            EntryStatus.WriteError => Tr.Get("errors.items.writeFailed"),
            EntryStatus.ReadError => Tr.Get("errors.items.readFailed"),
            _ => Tr.Get("errors.items.unknown"),
        };
        return $"{Path}: {reason}{(Message is null ? "" : $" ({Message})")}";
    }
}

/// <summary>Outcome of an operation.</summary>
/// <param name="SucceededCount">Number of files and folders that succeeded.</param>
/// <param name="Issues">Everything that did not.</param>
public sealed record OperationSummary(int SucceededCount, IReadOnlyList<EntryIssue> Issues)
{
    /// <summary>True if every requested item succeeded.</summary>
    public bool IsSuccess => Issues.Count == 0;

    /// <summary>True if an edit replaced the archive file.</summary>
    public bool ArchiveReplaced { get; init; }
}

/// <summary>Progress of a running operation. Reports may arrive on any thread.</summary>
/// <param name="Completed">Units done so far, usually bytes.</param>
/// <param name="Total">Total units, or 0 while unknown.</param>
/// <param name="CurrentPath">Path of the item being processed.</param>
public readonly record struct OperationProgress(ulong Completed, ulong Total, string? CurrentPath)
{
    /// <summary>Bytes of the current item done so far.</summary>
    public ulong CurrentCompleted { get; init; }

    /// <summary>Size of the current item in bytes, or 0 if it is unknown.</summary>
    public ulong CurrentTotal { get; init; }
}