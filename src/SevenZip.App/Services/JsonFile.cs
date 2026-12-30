using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SevenZip.App.Services;

/// <summary>Reads and writes small JSON files that the app can do without.</summary>
internal static class JsonFile
{
    /// <summary>Returns the content, or null if the file is missing, damaged or not readable.</summary>
    public static T? Load<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), type);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Replaces the file in one step. A failure is ignored: the values still apply until the app closes.</summary>
    public static void Save<T>(string path, T value, JsonTypeInfo<T> type)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(value, type));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}