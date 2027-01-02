namespace PituZip.Links;

/// <summary>Raised when something from a link cannot be read. The message is for the user.</summary>
public sealed class LinkException : IOException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="inner">The cause.</param>
    public LinkException(string message, Exception? inner = null) : base(message, inner) { }
}