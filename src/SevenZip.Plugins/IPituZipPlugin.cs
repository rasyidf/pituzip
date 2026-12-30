namespace SevenZip.Plugins;

/// <summary>Version of this contract.</summary>
public static class PluginApi
{
    /// <summary>
    /// The version the app implements. A plugin loads if its major version is the same and its minor version is not newer.
    /// </summary>
    public static Version Current { get; } = new(1, 0);
}

/// <summary>What a plugin may register. A plugin lists in its manifest what it needs.</summary>
public static class PluginCapabilities
{
    /// <summary>Output formats.</summary>
    public const string Formats = "formats";

    /// <summary>List columns, list views and side panels.</summary>
    public const string Views = "views";

    /// <summary>Checksum algorithms.</summary>
    public const string Checksums = "checksums";

    /// <summary>Encryption of whole archives. Such a plugin gets the passwords the user enters for it.</summary>
    public const string Encryption = "encryption";

    /// <summary>All of them.</summary>
    public static IReadOnlyList<string> All { get; } = [Formats, Views, Checksums, Encryption];
}

/// <summary>
/// Entry point of a plugin. The app looks for the one public class that implements it, creates it with its parameterless
/// constructor and calls <see cref="Initialize"/> once at startup.
/// </summary>
public interface IPituZipPlugin
{
    /// <summary>Registers what the plugin adds. If it throws, nothing of the plugin is used.</summary>
    void Initialize(IPluginContext context);
}

/// <summary>What a plugin can add, and what it can know about the app.</summary>
/// <remarks>Ids from plugins on disk must start with the plugin's own id and a dot. They are stored in the user's settings.</remarks>
public interface IPluginContext
{
    /// <summary>The version of the contract the app implements.</summary>
    Version HostApiVersion { get; }

    /// <summary>The plugin's id.</summary>
    string PluginId { get; }

    /// <summary>Folder the plugin was loaded from. For built-in modules, the app's folder.</summary>
    string PluginDirectory { get; }

    /// <summary>Adds a format to the New archive dialog. Needs <see cref="PluginCapabilities.Formats"/>.</summary>
    void AddFormat(IOutputFormat format);

    /// <summary>Adds a column that can be switched on in the list of an archive. Needs <see cref="PluginCapabilities.Views"/>.</summary>
    void AddColumn(ListColumn column);

    /// <summary>Adds another way to list the content of an archive. Needs <see cref="PluginCapabilities.Views"/>.</summary>
    void AddView(ItemsView view);

    /// <summary>Adds a panel to the sidebar of an open archive. Needs <see cref="PluginCapabilities.Views"/>.</summary>
    void AddPanel(SidePanel panel);

    /// <summary>Adds a checksum algorithm. Needs <see cref="PluginCapabilities.Checksums"/>.</summary>
    void AddChecksum(ChecksumAlgorithm algorithm);

    /// <summary>Adds a way to encrypt whole archives. Needs <see cref="PluginCapabilities.Encryption"/>.</summary>
    void AddEncryption(IArchiveEncryption encryption);
}