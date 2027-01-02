namespace PituZip.Links;

/// <summary>How long to wait for a server, and what to do if it does not come back.</summary>
public sealed record LinkOptions
{
    /// <summary>How long a server may send nothing.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The pauses before each new try after the connection was lost.</summary>
    public IReadOnlyList<TimeSpan> Pauses { get; init; } = [.. new[] { 0.5, 1, 2, 4, 8 }.Select(TimeSpan.FromSeconds)];

    /// <summary>
    /// Asked after all tries failed, with the reason. True tries again, and false gives up. It is called on the thread that
    /// reads, which has to wait for the answer. The token is that of the work, which can tell if anybody waits for it.
    /// </summary>
    public Func<string, CancellationToken, bool>? Lost { get; init; }
}