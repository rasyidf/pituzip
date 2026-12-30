namespace SevenZip.Engine;

/// <summary>Raised when the 7-Zip engine cannot complete an operation.</summary>
public class SevenZipException : Exception
{
    /// <summary>Creates the exception with a message.</summary>
    public SevenZipException(string message) : base(message) { }

    internal SevenZipException(string message, int hresult) : base($"{message} (0x{hresult:X8})") => HResult = hresult;
}

/// <summary>Raised when the file is not an archive the engine can open.</summary>
public sealed class UnsupportedArchiveException(string path)
    : SevenZipException($"'{path}' is not a supported archive, or it is damaged.");

/// <summary>Raised when an archive needs a password, or the given one does not open it.</summary>
public sealed class ArchivePasswordException(bool wasProvided)
    : SevenZipException(wasProvided ? "The password is wrong, or the archive is damaged." : "A password is required.")
{
    /// <summary>True if a password was given and rejected; false if none was given.</summary>
    public bool WasProvided { get; } = wasProvided;
}