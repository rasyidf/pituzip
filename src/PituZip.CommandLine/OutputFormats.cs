using PituZip.Engine;
using PituZip.Modules.Encryption;
using PituZip.Modules.Formats;
using PituZip.Plugins;

namespace PituZip.CommandLine;

/// <summary>Collects the formats and encryptions of the built-in modules, and finds the one that a file name asks for.</summary>
internal sealed class OutputFormats : IPluginContext
{
    private static readonly Dictionary<string, string> ShortNames = new(StringComparer.OrdinalIgnoreCase)
    {
        [".tgz"] = "tar.gz",
        [".txz"] = "tar.xz",
        [".tbz2"] = "tar.bz2",
        [".tzst"] = "tar.zst",
    };

    private readonly List<IOutputFormat> _formats = [];
    private readonly List<IArchiveEncryption> _encryptions = [];

    public OutputFormats()
    {
        new FormatsModule().Initialize(this);
        new EncryptionModule().Initialize(this);
    }

    public IReadOnlyList<IArchiveEncryption> Encryptions => _encryptions;

    Version IPluginContext.HostApiVersion => PluginApi.Current;

    string IPluginContext.PluginId => "pituzip";

    string IPluginContext.PluginDirectory => AppContext.BaseDirectory;

    /// <summary>Finds the encryption around an archive with this name, or null.</summary>
    public IArchiveEncryption? FindEncryption(string path) =>
        _encryptions.Find(e => path.EndsWith("." + e.Extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>Name of a folder for the content of an archive: "a" for a.7z, a.7z.001, a.tar.gz and a.zip.age.</summary>
    public string FolderNameFor(string path)
    {
        string file = Path.GetFileName(path);
        string name = FindEncryption(file) is { } encryption ? file[..^(encryption.Extension.Length + 1)] : file;
        name = Path.GetFileNameWithoutExtension(SplitFile.WholePath(name) ?? name);
        name = name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

        // Without an extension the folder would have the archive's own name.
        return name == file || name.Length == 0 ? Tr.Get("common.phrases.extractedFolder", file) : name;
    }

    /// <summary>Finds the format for a file name.</summary>
    /// <exception cref="UsageException">There is none.</exception>
    public IOutputFormat Find(string path)
    {
        string? extension = ShortNames.GetValueOrDefault(Path.GetExtension(path));
        return _formats.Where(f => f.Extension == extension || path.EndsWith("." + f.Extension, StringComparison.OrdinalIgnoreCase))
            .MaxBy(f => f.Extension.Length)
            ?? throw new UsageException($"The name of a new archive says its format. Use one of: {string.Join(", ", _formats.Select(f => f.Extension))}");
    }

    void IPluginContext.AddFormat(IOutputFormat format) => _formats.Add(format);

    void IPluginContext.AddEncryption(IArchiveEncryption encryption) => _encryptions.Add(encryption);

    void IPluginContext.AddColumn(ListColumn column) { }

    void IPluginContext.AddView(ItemsView view) { }

    void IPluginContext.AddPanel(SidePanel panel) { }

    void IPluginContext.AddChecksum(ChecksumAlgorithm algorithm) { }
}