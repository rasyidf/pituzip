using System.Security.Cryptography;
using System.Text;

using SevenZip.App.Services;

namespace SevenZip.App.Plugins;

/// <summary>
/// The user's decisions about plugins. Trust belongs to the exact files: if any of them changes, the user is asked again.
/// </summary>
public sealed class PluginPolicy(string filePath)
{
    private readonly Values _values = JsonFile.Load(filePath, StoredJson.Default.Policy) ?? new Values();

    /// <summary>True unless the user switched the plugin off.</summary>
    public bool IsEnabled(string id) => !_values.Disabled.Contains(id);

    /// <summary>True if the user trusted any version of the plugin.</summary>
    public bool WasTrusted(string id) => _values.Trusted.ContainsKey(id);

    /// <summary>True if the user trusted the plugin with exactly this content.</summary>
    public bool IsTrusted(string id, string hash) => _values.Trusted.TryGetValue(id, out string? trusted) && trusted == hash;

    /// <summary>Trusts this content, and no other version.</summary>
    public void Trust(string id, string hash)
    {
        _values.Trusted[id] = hash;
        JsonFile.Save(filePath, _values, StoredJson.Default.Policy);
    }

    /// <summary>Switches a plugin on or off.</summary>
    public void SetEnabled(string id, bool enabled)
    {
        _values.Disabled.Remove(id);
        if (!enabled)
        {
            _values.Disabled.Add(id);
        }

        JsonFile.Save(filePath, _values, StoredJson.Default.Policy);
    }

    /// <summary>Computes the SHA-256 of all names and files in a plugin's folder.</summary>
    public static string ComputeHash(string folder)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach ((string path, string name) in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            .Select(f => (f, Path.GetRelativePath(folder, f).Replace('\\', '/'))).OrderBy(f => f.Item2, StringComparer.Ordinal))
        {
            // The length keeps the end of one file apart from the start of the next.
            byte[] content = File.ReadAllBytes(path);
            hash.AppendData(Encoding.UTF8.GetBytes($"{name}\0{content.Length}\0"));
            hash.AppendData(content);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal sealed record Values
    {
        public HashSet<string> Disabled { get; set; } = [];

        public Dictionary<string, string> Trusted { get; set; } = [];
    }
}