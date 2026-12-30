using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32;

namespace SevenZip.App.Services.Integration;

/// <summary>
/// Adds the app to the registry of the current user. Windows lets only the user choose the default apps, so this offers the
/// app for archives and opens the settings for that.
/// </summary>
/// <param name="program">Path of the app.</param>
[SupportedOSPlatform("windows")]
internal sealed class WindowsIntegration(string program) : ISystemIntegration
{
    private const string Classes = @"Software\Classes";
    private const string Own = @"Software\PituZip";
    private const string ProgramId = "PituZip.Archive";
    private const string Compress = "PituZip.Compress";
    private const string ExtractHere = "PituZip.ExtractHere";
    private const string ExtractToFolder = "PituZip.ExtractToFolder";

    /// <inheritdoc />
    public string? Obstacle => null;

    /// <inheritdoc />
    public bool CanSetApps => false;

    /// <inheritdoc />
    public bool HasContextMenu => true;

    /// <inheritdoc />
    public string OwnId => ProgramId;

    /// <inheritdoc />
    public string? UsualId => null;

    /// <summary>
    /// True if the entries are there and start this copy of the app. A copy that was moved has to be added again.
    /// </summary>
    public bool IsInContextMenu
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey($@"{Classes}\{ProgramId}\shell\open\command");
            return key?.GetValue(null) as string == Command(program);
        }

        set
        {
            foreach (string key in KeysToRemove())
            {
                Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            }

            using (RegistryKey? registered = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", writable: true))
            {
                registered?.DeleteValue("PituZip", throwOnMissingValue: false);
            }

            foreach (string extension in ArchiveType.All.Select(t => t.Extension))
            {
                using RegistryKey? offered = Registry.CurrentUser.OpenSubKey($@"{Classes}\.{extension}\OpenWithProgids", writable: true);
                offered?.DeleteValue(ProgramId, throwOnMissingValue: false);
            }

            if (value)
            {
                foreach ((string path, string? name, string text) in Entries(program))
                {
                    using RegistryKey key = Registry.CurrentUser.CreateSubKey(path);
                    key.SetValue(name, text);
                }
            }

            // The Explorer reads the list of apps again.
            SHChangeNotify(0x08000000, 0, 0, 0);
        }
    }

    /// <summary>All values to write below the key of the current user.</summary>
    /// <param name="program">Path of the app.</param>
    internal static IEnumerable<(string Key, string? Name, string Value)> Entries(string program)
    {
        string icon = $"\"{program}\",0";
        yield return ($@"{Classes}\{ProgramId}", null, "Archive");
        yield return ($@"{Classes}\{ProgramId}\DefaultIcon", null, icon);
        yield return ($@"{Classes}\{ProgramId}\shell\open\command", null, Command(program));
        yield return ($@"{Own}\Capabilities", "ApplicationName", "PituZip");
        yield return ($@"{Own}\Capabilities", "ApplicationDescription", "Open, create and extract archives");
        yield return (@"Software\RegisteredApplications", "PituZip", $@"{Own}\Capabilities");
        foreach (string target in new[] { "*", "Directory" })
        {
            foreach ((string Key, string? Name, string Value) entry in Verb($@"{Classes}\{target}\shell\{Compress}", Tr.Get("integration.explorerMenu.compress"), "--compress"))
            {
                yield return entry;
            }
        }

        foreach (string extension in ArchiveType.All.Select(t => t.Extension))
        {
            yield return ($@"{Own}\Capabilities\FileAssociations", $".{extension}", ProgramId);
            yield return ($@"{Classes}\.{extension}\OpenWithProgids", ProgramId, string.Empty);
            string shell = $@"{Classes}\SystemFileAssociations\.{extension}\shell";
            foreach ((string Key, string? Name, string Value) entry in Verb($@"{shell}\{ExtractHere}", Tr.Get("integration.explorerMenu.extractHere"), "--extract-here")
                .Concat(Verb($@"{shell}\{ExtractToFolder}", Tr.Get("integration.explorerMenu.extractToFolder"), "--extract-to-folder")))
            {
                yield return entry;
            }
        }

        IEnumerable<(string Key, string? Name, string Value)> Verb(string key, string label, string option) =>
        [
            (key, null, label),
            (key, "Icon", icon),
            ($@"{key}\command", null, Command(program, option)),
        ];
    }

    /// <summary>Keys that belong only to this app.</summary>
    internal static IEnumerable<string> KeysToRemove() =>
    [
        $@"{Classes}\{ProgramId}", Own, $@"{Classes}\*\shell\{Compress}", $@"{Classes}\Directory\shell\{Compress}",
        .. ArchiveType.All.SelectMany(t => new[] { ExtractHere, ExtractToFolder }
            .Select(v => $@"{Classes}\SystemFileAssociations\.{t.Extension}\shell\{v}")),
    ];

    /// <inheritdoc />
    public Task<IReadOnlyList<TypeState>> ReadAsync() => Task.FromResult<IReadOnlyList<TypeState>>([]);

    /// <inheritdoc />
    public Task<bool> SetAppAsync(ArchiveType type, string id) => Task.FromResult(false);

    /// <inheritdoc />
    public void OpenSystemSettings()
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=PituZip") { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // There is nothing better to open.
        }
    }

    private static string Command(string program, string? option = null) =>
        option is null ? $"\"{program}\" \"%1\"" : $"\"{program}\" {option} \"%1\"";

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, nint first, nint second);
}