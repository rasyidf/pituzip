namespace PituZip.Engine;

/// <summary>A stream whose reads can take long, such as one from a server. An archive tells it when the user stops the work.</summary>
public interface ICancellableStream
{
    /// <summary>Ends reads that are waiting. None between two operations.</summary>
    CancellationToken CancellationToken { get; set; }
}