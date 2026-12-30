namespace SevenZip.App.Services;

/// <summary>Remembers recently opened archives in a small JSON file. Only paths are stored, never passwords.</summary>
/// <param name="filePath">Where the list is kept.</param>
public sealed class RecentFiles(string filePath)
{
    /// <summary>Most entries kept; older ones drop off.</summary>
    public const int Limit = 8;

    private List<string>? _paths;

    /// <summary>The usual location in the user's application data folder.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PituZip", "recent.json");

    /// <summary>Archive paths, newest first.</summary>
    public IReadOnlyList<string> Paths => _paths ??= Load();

    /// <summary>Puts an archive at the top of the list.</summary>
    public void Add(string path) => Save([path, .. Paths.Where(p => p != path).Take(Limit - 1)]);

    /// <summary>Takes one archive off the list. The archive itself is not touched.</summary>
    public void Remove(string path) => Save([.. Paths.Where(p => p != path)]);

    /// <summary>Empties the list.</summary>
    public void Clear() => Save([]);

    private List<string> Load() =>
        [.. (JsonFile.Load(filePath, StoredJson.Default.Paths) ?? []).OfType<string>().Where(Path.IsPathFullyQualified).Take(Limit)];

    private void Save(List<string> paths)
    {
        _paths = paths;
        JsonFile.Save(filePath, paths, StoredJson.Default.Paths);
    }
}