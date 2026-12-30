using System.Text.Json;
using System.Text.RegularExpressions;

using SevenZip.Plugins;

namespace SevenZip.App.Plugins;

/// <summary>Content of a plugin's plugin.json.</summary>
public sealed partial record PluginManifest
{
    /// <summary>Name of the file in the plugin's folder.</summary>
    public const string FileName = "plugin.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Unique and stable: lower-case letters, digits, dots and hyphens, such as "acme.reports".</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Name for display.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The plugin's own version.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>The <see cref="PluginApi"/> version it was built for.</summary>
    public string ApiVersion { get; init; } = string.Empty;

    /// <summary>File name of the assembly with the plugin.</summary>
    public string EntryAssembly { get; init; } = string.Empty;

    /// <summary>What it registers; see <see cref="PluginCapabilities"/>.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>Who made it.</summary>
    public string? Author { get; init; }

    /// <summary>What it does.</summary>
    public string? Description { get; init; }

    /// <summary>Reads a manifest.</summary>
    /// <exception cref="PluginException">It is not valid; the message lists every problem.</exception>
    public static PluginManifest Parse(string json)
    {
        PluginManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<PluginManifest>(json, Options) ?? throw new PluginException($"{FileName} is empty.");
        }
        catch (JsonException e)
        {
            throw new PluginException($"{FileName} is not valid JSON: {e.Message}");
        }

        List<string> problems = [.. manifest.FindProblems()];
        return problems.Count == 0 ? manifest : throw new PluginException(string.Join(' ', problems));
    }

    private IEnumerable<string> FindProblems()
    {
        if (Id is not { Length: <= 64 } || !IdPattern().IsMatch(Id))
        {
            yield return "The id must be 1 to 64 lower-case letters, digits, dots or hyphens.";
        }

        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Version))
        {
            yield return "Name and version are required.";
        }

        if (!System.Version.TryParse(ApiVersion, out Version? api))
        {
            yield return "apiVersion must be a version such as 1.0.";
        }
        else if (api.Major != PluginApi.Current.Major || api.Minor > PluginApi.Current.Minor)
        {
            yield return $"It was made for plugin API {api}, but this version of PituZip has {PluginApi.Current}.";
        }

        if (string.IsNullOrEmpty(EntryAssembly) || EntryAssembly.IndexOfAny(['/', '\\']) >= 0
            || !EntryAssembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            yield return "entryAssembly must be the name of a .dll file in the plugin's folder.";
        }

        if (Capabilities is null || Capabilities.Count == 0 || Capabilities.Except(PluginCapabilities.All).Any())
        {
            yield return $"capabilities must list one or more of: {string.Join(", ", PluginCapabilities.All)}.";
        }
    }

    [GeneratedRegex("^[a-z0-9]([a-z0-9.-]*[a-z0-9])?$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}