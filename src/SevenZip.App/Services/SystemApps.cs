using System.Diagnostics;
using System.Runtime.Versioning;

namespace SevenZip.App.Services;

/// <summary>Another program on this computer.</summary>
/// <param name="Name">Name for display.</param>
/// <param name="Path">Its bundle or executable.</param>
public sealed record SystemApp(string Name, string Path);

/// <summary>Finds programs for a kind of file, and starts them.</summary>
internal static class SystemApps
{
    /// <summary>
    /// The programs for files with this name, the usual one first. Only macOS tells this; elsewhere the list is empty.
    /// </summary>
    /// <param name="fileName">Name of the file. It does not have to exist.</param>
    public static IReadOnlyList<SystemApp> For(string fileName) =>
        OperatingSystem.IsMacOS() && Path.GetExtension(fileName) is { Length: > 1 } extension ? FindOnMac(extension[1..]) : [];

    /// <summary>True if the system has its own window to choose a program.</summary>
    public static bool HasSystemChooser => OperatingSystem.IsWindows();

    /// <summary>How to open a file with a program.</summary>
    /// <param name="path">The file.</param>
    /// <param name="app">The program, or null for the system's own window, see <see cref="HasSystemChooser"/>.</param>
    public static ProcessStartInfo Open(string path, SystemApp? app) =>
        // Windows wants the path as it is, without quotes.
        app is null ? new ProcessStartInfo("rundll32.exe", $"shell32.dll,OpenAs_RunDLL {path}")
        : OperatingSystem.IsMacOS() ? new ProcessStartInfo("/usr/bin/open", ["-a", app.Path, path])
        : new ProcessStartInfo(app.Path, [path]);

    [SupportedOSPlatform("macos")]
    private static IReadOnlyList<SystemApp> FindOnMac(string extension)
    {
        ObjectiveC.Load("AppKit");
        ObjectiveC.Load("UniformTypeIdentifiers");
        nint type = ObjectiveC.Send(ObjectiveC.GetClass("UTType"), ObjectiveC.Selector("typeWithFilenameExtension:"), ObjectiveC.ToString(extension));
        if (type == 0)
        {
            return [];
        }

        nint workspace = ObjectiveC.Send(ObjectiveC.GetClass("NSWorkspace"), ObjectiveC.Selector("sharedWorkspace"));
        nint usual = ObjectiveC.Send(workspace, ObjectiveC.Selector("URLForApplicationToOpenContentType:"), type);
        nint all = ObjectiveC.Send(workspace, ObjectiveC.Selector("URLsForApplicationsToOpenContentType:"), type);
        return [.. ObjectiveC.Items(all).Prepend(usual).Where(u => u != 0)
            .Select(u => ObjectiveC.FromString(ObjectiveC.Send(u, ObjectiveC.Selector("path")))).OfType<string>()
            .Where(p => !AppContext.BaseDirectory.StartsWith(p + "/", StringComparison.Ordinal))
            // The same program can be there more than once, such as in several versions.
            .Select(p => new SystemApp(Path.GetFileNameWithoutExtension(p), p)).DistinctBy(a => a.Name)];
    }
}