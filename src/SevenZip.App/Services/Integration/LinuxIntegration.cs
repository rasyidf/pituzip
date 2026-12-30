using System.ComponentModel;
using System.Diagnostics;

namespace SevenZip.App.Services.Integration;

/// <summary>Chooses apps for file types with xdg-mime, which all common desktops follow.</summary>
internal sealed class LinuxIntegration : ISystemIntegration
{
    private static string Applications => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "applications");

    /// <inheritdoc />
    public string? Obstacle => File.Exists(Path.Combine(Applications, OwnId)) ? null : Tr.Get("integration.obstacles.linuxInstall");

    /// <inheritdoc />
    public bool CanSetApps => true;

    /// <inheritdoc />
    public bool HasContextMenu => false;

    /// <inheritdoc />
    public bool IsInContextMenu { get => false; set { } }

    /// <inheritdoc />
    public string OwnId => "pituzip.desktop";

    /// <inheritdoc />
    public string? UsualId => null;

    /// <inheritdoc />
    public async Task<IReadOnlyList<TypeState>> ReadAsync() => await Task.WhenAll(ArchiveType.All.Select(async type =>
    {
        string? id = (await RunAsync("query", "default", type.MimeTypes[0]))?.Trim() is { Length: > 0 } found ? found : null;
        return new TypeState(type, id is null ? null : NameOf(id), id, id == OwnId);
    }));

    /// <inheritdoc />
    public async Task<bool> SetAppAsync(ArchiveType type, string id) => await RunAsync(["default", id, .. type.MimeTypes]) is not null;

    /// <inheritdoc />
    public void OpenSystemSettings() { }

    /// <summary>The name in the entry of the app, or the name of the entry.</summary>
    private static string NameOf(string id)
    {
        string? file = new[] { Applications, "/usr/local/share/applications", "/usr/share/applications" }
            .Select(f => Path.Combine(f, id)).FirstOrDefault(File.Exists);
        try
        {
            return file is null ? id : File.ReadLines(file).FirstOrDefault(l => l.StartsWith("Name=", StringComparison.Ordinal))?[5..] ?? id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return id;
        }
    }

    /// <summary>Returns what xdg-mime writes, or null if it fails or is not there.</summary>
    private static async Task<string?> RunAsync(params string[] arguments)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo("xdg-mime", arguments) { RedirectStandardOutput = true });
            if (process is null)
            {
                return null;
            }

            string text = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            return process.ExitCode == 0 ? text : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}