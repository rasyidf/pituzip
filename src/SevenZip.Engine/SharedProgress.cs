namespace SevenZip.Engine;

/// <summary>Adds up the progress of several threads that work on parts of one operation.</summary>
/// <param name="progress">Receives the sum, from one thread at a time.</param>
/// <param name="total">Bytes of all parts together.</param>
internal sealed class SharedProgress(IProgress<OperationProgress> progress, ulong total)
{
    private readonly Lock _lock = new();
    private ulong _completed;

    /// <summary>Creates the receiver for one thread.</summary>
    public IProgress<OperationProgress> AddPart() => new Part(this);

    private sealed class Part(SharedProgress owner) : IProgress<OperationProgress>
    {
        private ulong _last;

        public void Report(OperationProgress value)
        {
            lock (owner._lock)
            {
                // An engine that starts over must not make the sum wrap around.
                if (value.Completed > _last)
                {
                    owner._completed += value.Completed - _last;
                    _last = value.Completed;
                }

                owner.Report(value.CurrentPath);
            }
        }
    }

    private void Report(string? path) => progress.Report(new OperationProgress(_completed, total, path));
}