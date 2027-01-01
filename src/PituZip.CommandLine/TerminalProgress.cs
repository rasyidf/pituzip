using PituZip.Engine;

namespace PituZip.CommandLine;

/// <summary>Shows how far the work is, in one line that is removed at the end.</summary>
/// <param name="error">The terminal.</param>
internal sealed class TerminalProgress(TextWriter error) : IProgress<OperationProgress>, IDisposable
{
    private readonly Lock _lock = new();
    private int _shown = -1;

    public void Report(OperationProgress value)
    {
        if (value.Total == 0)
        {
            return;
        }

        int percent = (int)(Math.Min(value.Completed, value.Total) * 100d / value.Total);
        lock (_lock)
        {
            if (percent != _shown)
            {
                _shown = percent;
                error.Write($"\r{percent,3} %");
            }
        }
    }

    public void Dispose()
    {
        if (_shown >= 0)
        {
            error.Write("\r     \r");
        }
    }
}