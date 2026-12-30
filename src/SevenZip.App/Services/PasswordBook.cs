using System.IO.Enumeration;
using System.Text;
using System.Text.Json;

using SevenZip.App.Services.Secrets;

namespace SevenZip.App.Services;

/// <summary>A saved password.</summary>
/// <param name="Pattern">Names of the archives it is for, such as <c>backup-*.7z; photos.zip</c>.</param>
/// <param name="Password">The password.</param>
public sealed record SavedPassword(string Pattern, string Password)
{
    /// <summary>True if the password is for an archive with this name.</summary>
    /// <param name="fileName">Name without the folder.</param>
    public bool Fits(string fileName) => Pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(p => FileSystemName.MatchesSimpleExpression(p.Normalize(NormalizationForm.FormC), fileName.Normalize(NormalizationForm.FormC)));

    /// <summary>The pattern only, so that the password cannot end up in a log.</summary>
    public override string ToString() => Pattern;
}

/// <summary>The passwords the user saved. They are kept by the system, and only if the user turned this on.</summary>
/// <param name="settings">Says whether passwords are saved.</param>
/// <param name="store">Keeps them.</param>
public sealed class PasswordBook(AppSettings settings, ISecretStore store)
{
    private readonly SemaphoreSlim _lock = new(1);
    private IReadOnlyList<SavedPassword>? _saved;
    private bool _failed;

    /// <summary>True if the user wants to save passwords.</summary>
    public bool IsOn => settings.SavePasswords;

    /// <summary>Where the passwords are, for the user.</summary>
    public string StoreName => store.Name;

    /// <summary>Returns the passwords for an archive, or none if they cannot be read: then the user is asked for one.</summary>
    /// <param name="fileName">Name of the archive.</param>
    public async Task<IReadOnlyList<string>> FindAsync(string fileName)
    {
        // Someone who did not allow the access is not asked again for every archive.
        if (!IsOn || _failed)
        {
            return [];
        }

        try
        {
            return [.. (await ListAsync()).Where(p => p.Fits(fileName)).Select(p => p.Password).Distinct()];
        }
        catch (SecretStoreException)
        {
            return [];
        }
    }

    /// <summary>Returns all saved passwords, the newest first.</summary>
    /// <exception cref="SecretStoreException">They cannot be read.</exception>
    public Task<IReadOnlyList<SavedPassword>> ListAsync() => ChangeAsync(change: null);

    /// <summary>Saves a password.</summary>
    /// <exception cref="SecretStoreException">It was not saved.</exception>
    public Task AddAsync(SavedPassword password) => ChangeAsync(all => [password, .. all.Where(p => p != password)]);

    /// <summary>Deletes a password.</summary>
    /// <exception cref="SecretStoreException">It was not deleted.</exception>
    public Task RemoveAsync(SavedPassword password) => ChangeAsync(all => [.. all.Where(p => p != password)]);

    private async Task<IReadOnlyList<SavedPassword>> ChangeAsync(Func<IReadOnlyList<SavedPassword>, IReadOnlyList<SavedPassword>>? change)
    {
        await _lock.WaitAsync();
        try
        {
            // Not on the UI thread, as the system may ask the user first. Another window of the app may have changed them,
            // so they are read again before a change. If that fails nothing is written, or the others would be lost.
            _saved = await Task.Run(() =>
            {
                IReadOnlyList<SavedPassword> all = _saved is null || change is not null ? Read() : _saved;
                if (change is null)
                {
                    return all;
                }

                all = change(all);
                store.Write(all.Count == 0 ? null : JsonSerializer.Serialize([.. all], StoredJson.Default.Passwords));
                return all;
            });
            _failed = false;
            return _saved;
        }
        catch (SecretStoreException)
        {
            _failed = true;
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    private IReadOnlyList<SavedPassword> Read()
    {
        try
        {
            return store.Read() is { } text
                ? [.. (JsonSerializer.Deserialize(text, StoredJson.Default.Passwords) ?? []).OfType<SavedPassword>().Where(p => p is { Pattern: not null, Password: not null })]
                : [];
        }
        catch (JsonException e)
        {
            throw new SecretStoreException(Tr.Get("passwords.errors.damaged"), e);
        }
    }
}