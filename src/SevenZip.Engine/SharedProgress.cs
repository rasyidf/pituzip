namespace SevenZip.Engine;

/// <summary>Adds up the progress of several threads that work on parts of one operation.</summary>
/// <param name="progress">Receives the sum, from one thread at a time.</param>
/// <param name="total">Bytes of all parts together.</param>
internal sealed class SharedProgress(IProgress<OperationProgress> progress, ulong total)
{
    private readonly Lock _lock = new();
    private ulong _completed;
    private Part? _shown;
    private OperationProgress _item;

    /// <summary>Creates the receiver for one thread. Dispose it when the thread is done.</summary>
    public Part AddPart() => new(this);

    /// <summary>Receives the progress of one thread.</summary>
    internal sealed class Part(SharedProgress owner) : IProgress<OperationProgress>, IDisposable
    {
        private ulong _last;

        /// <inheritdoc />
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

                // Only the items of one thread are shown, as they would otherwise change back and forth.
                owner._shown ??= this;
                if (owner._shown == this)
                {
                    owner._item = value;
                }

                owner.Report();
            }
        }

        /// <summary>Lets another thread show its items.</summary>
        public void Dispose()
        {
            lock (owner._lock)
            {
                if (owner._shown == this)
                {
                    owner._shown = null;
                }
            }
        }
    }

    private void Report() => progress.Report(_item with { Completed = _completed, Total = total });
}