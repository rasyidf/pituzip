using SevenZip.App.Services;

namespace SevenZip.App.Models;

/// <summary>What the user wants to do after a preview.</summary>
/// <param name="Index">The file that was shown last.</param>
/// <param name="UseDefaultApp">Open it with its usual app. Otherwise with <paramref name="App"/>.</param>
/// <param name="App">The app to open it with, or null to let the user choose one.</param>
public sealed record PreviewAnswer(int Index, bool UseDefaultApp, SystemApp? App = null);

/// <summary>The files that the preview window can go through.</summary>
/// <param name="names">Names of the files, in the order of the list.</param>
/// <param name="index">The file to start with.</param>
/// <param name="first">Its preview.</param>
/// <param name="load">Reads another one. Returns null if that failed or was cancelled.</param>
/// <param name="cancel">Stops reading.</param>
public sealed class PreviewSession(IReadOnlyList<string> names, int index, FilePreview first, Func<int, Task<FilePreview?>> load, Action cancel)
{
    /// <summary>Names of the files.</summary>
    public IReadOnlyList<string> Names => names;

    /// <summary>The file to start with.</summary>
    public int Index => index;

    /// <summary>Its preview.</summary>
    public FilePreview First => first;

    /// <summary>Reads the preview of a file. Returns null if that failed or was cancelled.</summary>
    /// <param name="number">Place in <see cref="Names"/>.</param>
    public Task<FilePreview?> LoadAsync(int number) => load(number);

    /// <summary>Stops reading.</summary>
    public void Cancel() => cancel();
}