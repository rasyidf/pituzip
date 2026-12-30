using SevenZip.App.Services;
using SevenZip.App.Services.Secrets;

namespace SevenZip.App.ViewModels;

/// <summary>Finds the password for one archive: first the saved ones that fit its name, then by asking the user.</summary>
/// <param name="dialogs">Asks the user.</param>
/// <param name="book">The saved passwords, or null for none.</param>
/// <param name="fileName">Name of the archive.</param>
internal sealed class PasswordFinder(IDialogService dialogs, PasswordBook? book, string fileName)
{
    private Queue<string>? _saved;
    private bool _lastWasSaved;
    private SavedPassword? _toSave;

    /// <summary>True if the user entered a password that did not work.</summary>
    public bool UserWasWrong { get; private set; }

    /// <summary>Returns the next password to try, or null if the user cancelled.</summary>
    /// <param name="previousWasWrong">True if there was one before that did not work.</param>
    public async Task<string?> NextAsync(bool previousWasWrong)
    {
        // The user did not enter the saved ones, so a message about them would only confuse.
        UserWasWrong |= previousWasWrong && !_lastWasSaved;
        _toSave = null;
        _saved ??= new Queue<string>(book is null ? [] : await book.FindAsync(fileName));
        _lastWasSaved = _saved.TryDequeue(out string? saved);
        if (_lastWasSaved)
        {
            return saved;
        }

        if (await dialogs.AskPasswordAsync(fileName, UserWasWrong, book is { IsOn: true }) is not { } answer)
        {
            return null;
        }

        _toSave = answer.RememberFor is { } pattern ? new SavedPassword(pattern, answer.Password) : null;
        return answer.Password;
    }

    /// <summary>Call this when the last password worked. Saves it if the user wants that.</summary>
    public async Task AcceptAsync()
    {
        if (_toSave is not { } password || book is null)
        {
            return;
        }

        _toSave = null;
        try
        {
            await book.AddAsync(password);
        }
        catch (SecretStoreException e)
        {
            await dialogs.ShowMessageAsync(Tr.Get("passwords.errors.notSaved"), e.Message);
        }
    }
}