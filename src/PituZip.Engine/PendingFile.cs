namespace PituZip.Engine;

/// <summary>
/// A file being extracted. Data goes to a temporary file beside the target and is moved into place
/// on success, so a failed or cancelled run never leaves a partial file or damages an existing one.
/// </summary>
internal sealed class PendingFile : IDisposable
{
    private readonly string _target;
    private readonly string _temporary;
    private readonly OverwriteMode _overwrite;
    private bool _isMoved;

    private PendingFile(string target, string temporary, OverwriteMode overwrite, FileStream stream)
    {
        _target = target;
        _temporary = temporary;
        _overwrite = overwrite;
        Stream = stream;
    }

    public FileStream Stream { get; }

    /// <summary>Opens a temporary file beside the target.</summary>
    /// <param name="target">Full path the file gets in the end.</param>
    /// <param name="overwrite">What to do with an existing file.</param>
    /// <param name="downloadMark">Mark for the file and new folders, if the archive has one.</param>
    /// <param name="knownFolders">Folders this run has created or found, so that each is looked at once. Gets the new ones.</param>
    public static PendingFile Create(string target, OverwriteMode overwrite, string? downloadMark, HashSet<string> knownFolders)
    {
        string folder = Path.GetDirectoryName(target)!;
        if (!knownFolders.Contains(folder))
        {
            DownloadMark.CreateDirectory(folder, downloadMark);
            knownFolders.Add(folder);
        }

        string temporary = Path.Combine(folder, $".{Guid.NewGuid():N}.7zpart");
        var file = new PendingFile(target, temporary, overwrite, Open());

        // Now, because the item's permissions may make it read-only later.
        DownloadMark.Write(temporary, downloadMark);
        return file;

        FileStream Open()
        {
            try
            {
                return new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);
            }
            catch (DirectoryNotFoundException)
            {
                // Someone deleted the folder after it was created.
                DownloadMark.CreateDirectory(folder, downloadMark);
                return new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);
            }
        }
    }

    /// <summary>Applies the item's time and permissions and moves the file to its final name.</summary>
    public void Commit(ArchiveEntry entry)
    {
        // Closes the file even if the last write fails, so that Dispose does not try it again.
        using (Stream)
        {
            // Everything has to be written before the time is set, because writing changes it.
            Stream.Flush();
            if (entry.ModifiedUtc is { } modified)
            {
                File.SetLastWriteTimeUtc(Stream.SafeFileHandle, modified);
            }

            if (!OperatingSystem.IsWindows() && entry.UnixMode is { } mode)
            {
                // Never take setuid, setgid, sticky or group/other write from an untrusted archive.
                const UnixFileMode allowed = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
                File.SetUnixFileMode(Stream.SafeFileHandle, (mode & allowed) | UnixFileMode.UserRead);
            }
        }

        if (_overwrite == OverwriteMode.Rename)
        {
            File.Move(_temporary, FindFreeName(_target), overwrite: false);
            _isMoved = true;
            return;
        }

        if (_overwrite == OverwriteMode.RenameExisting && File.Exists(_target))
        {
            File.Move(_target, FindFreeName(_target), overwrite: false);
        }

        File.Move(_temporary, _target, _overwrite == OverwriteMode.Overwrite);
        _isMoved = true;
    }

    /// <summary>Adds a number to the name if it is taken.</summary>
    internal static string FindFreeName(string target)
    {
        string candidate = target;
        for (int i = 1; Path.Exists(candidate); i++)
        {
            string name = $"{Path.GetFileNameWithoutExtension(target)} ({i}){Path.GetExtension(target)}";
            candidate = Path.Combine(Path.GetDirectoryName(target)!, name);
        }

        return candidate;
    }

    /// <summary>Closes the file and deletes the temporary copy if it was not moved into place.</summary>
    public void Dispose()
    {
        Stream.Dispose();
        if (!_isMoved)
        {
            File.Delete(_temporary);
        }
    }
}