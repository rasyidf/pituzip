using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.ViewModels;

/// <summary>Asks the user about existing files, on behalf of an engine thread, and remembers an answer that is meant for all.</summary>
/// <param name="dialogs">Shows the question.</param>
internal sealed class OverwriteQuestions(IDialogService dialogs)
{
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly Dictionary<ArchiveEntry, OverwriteMode> _answered = new(ReferenceEqualityComparer.Instance);
    private OverwriteMode? _forAll;

    /// <summary>Waits for the answer. Returns null if the user wants to stop.</summary>
    public OverwriteMode? Ask(OverwriteQuestion question, CancellationToken cancellationToken)
    {
        // After a wrong password the same item comes again.
        if (_forAll is { } mode || _answered.TryGetValue(question.Entry, out mode))
        {
            return mode;
        }

        var answer = new TaskCompletionSource<OverwriteAnswer?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_ui is null)
        {
            Show(null);
        }
        else
        {
            _ui.Post(Show, null);
        }

        // Closing the app cancels the run and then waits for this thread, so waiting has to end with it.
        answer.Task.Wait(cancellationToken);
        _forAll = answer.Task.Result is { ForAll: true } final ? final.Mode : null;
        if (answer.Task.Result is { } given)
        {
            _answered[question.Entry] = given.Mode;
        }

        return answer.Task.Result?.Mode;

        async void Show(object? state)
        {
            try
            {
                answer.SetResult(await dialogs.AskOverwriteAsync(question));
            }
            catch (Exception e)
            {
                answer.SetException(e);
            }
        }
    }
}