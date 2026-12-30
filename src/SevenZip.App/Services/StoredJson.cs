using System.Text.Json;
using System.Text.Json.Serialization;

using SevenZip.App.Plugins;

namespace SevenZip.App.Services;

/// <summary>Reads and writes the app's JSON files without reflection, which an app that is compiled ahead of time does not have.</summary>
/// <remarks>
/// A property with "init" loses its default when the file does not have it. Types with defaults that matter use "set" instead.
/// </remarks>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(AppSettings.Values), TypeInfoPropertyName = "Settings")]
[JsonSerializable(typeof(PluginPolicy.Values), TypeInfoPropertyName = "Policy")]
[JsonSerializable(typeof(List<string>), TypeInfoPropertyName = "Paths")]
[JsonSerializable(typeof(List<SavedPassword>), TypeInfoPropertyName = "Passwords")]
internal sealed partial class StoredJson : JsonSerializerContext;

/// <summary>Reads plugin.json files, which people write by hand.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(PluginManifest))]
internal sealed partial class ManifestJson : JsonSerializerContext;