using SevenZip.Modules.Encryption;
using SevenZip.Modules.Formats;
using SevenZip.Modules.Views;
using SevenZip.Plugins;

namespace SevenZip.App.Plugins;

/// <summary>A plugin tried to register something that is not allowed.</summary>
public sealed class PluginException(string message) : Exception(message);

/// <summary>Everything the built-in modules and the plugins have added to the app.</summary>
public sealed class ExtensionRegistry
{
    private readonly List<IOutputFormat> _formats = [];
    private readonly List<ListColumn> _columns = [];
    private readonly List<ItemsView> _views = [];
    private readonly List<SidePanel> _panels = [];
    private readonly List<ChecksumAlgorithm> _checksums = [];
    private readonly List<IArchiveEncryption> _encryptions = [];

    /// <summary>Formats for new archives.</summary>
    public IReadOnlyList<IOutputFormat> Formats => _formats;

    /// <summary>Columns for the list of an archive.</summary>
    public IReadOnlyList<ListColumn> Columns => _columns;

    /// <summary>Ways to list an archive; the first is the default.</summary>
    public IReadOnlyList<ItemsView> Views => _views;

    /// <summary>Panels for the sidebar.</summary>
    public IReadOnlyList<SidePanel> Panels => _panels;

    /// <summary>Checksum algorithms.</summary>
    public IReadOnlyList<ChecksumAlgorithm> Checksums => _checksums;

    /// <summary>Ways to encrypt whole archives, whatever their format.</summary>
    public IReadOnlyList<IArchiveEncryption> Encryptions => _encryptions;

    /// <summary>Creates a registry with the modules that come with the app.</summary>
    public static ExtensionRegistry CreateBuiltIn()
    {
        var registry = new ExtensionRegistry();
        (string Id, IPituZipPlugin Module)[] modules =
        [
            ("formats", new FormatsModule()),
            ("views", new ViewsModule()),
            ("encryption", new EncryptionModule()),
        ];
        foreach ((string id, IPituZipPlugin module) in modules)
        {
            registry.Add(module, id, AppContext.BaseDirectory, PluginCapabilities.All, isBuiltIn: true);
        }

        return registry;
    }

    /// <summary>Runs a plugin and keeps what it registers, or nothing at all if any of it is not valid.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="id">Its id.</param>
    /// <param name="folder">Its folder.</param>
    /// <param name="capabilities">What it may register.</param>
    /// <param name="isBuiltIn">Built-in modules may use ids without a prefix.</param>
    /// <exception cref="PluginException">The plugin broke a rule. Its own exceptions pass through as they are.</exception>
    public void Add(IPituZipPlugin plugin, string id, string folder, IReadOnlyCollection<string> capabilities, bool isBuiltIn = false)
    {
        var context = new Context(id, folder, capabilities, isBuiltIn);
        plugin.Initialize(context);
        CheckFree("Format", _formats.Select(f => f.Id), context.Added._formats.Select(f => f.Id));
        CheckFree("Column", _columns.Select(c => c.Id), context.Added._columns.Select(c => c.Id));
        CheckFree("View", _views.Select(v => v.Id), context.Added._views.Select(v => v.Id));
        CheckFree("Panel", _panels.Select(p => p.Id), context.Added._panels.Select(p => p.Id));
        CheckFree("Checksum", _checksums.Select(c => c.Id), context.Added._checksums.Select(c => c.Id));
        CheckFree("Encryption", _encryptions.Select(e => e.Id), context.Added._encryptions.Select(e => e.Id));
        _formats.AddRange(context.Added._formats);
        _columns.AddRange(context.Added._columns);
        _views.AddRange(context.Added._views);
        _panels.AddRange(context.Added._panels);
        _checksums.AddRange(context.Added._checksums);
        _encryptions.AddRange(context.Added._encryptions);
    }

    private static void CheckFree(string kind, IEnumerable<string> existing, IEnumerable<string> added)
    {
        var known = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (added.FirstOrDefault(id => !known.Add(id)) is { } taken)
        {
            throw new PluginException($"{kind} '{taken}' is already registered.");
        }
    }

    /// <summary>Collects what one plugin registers.</summary>
    private sealed class Context(string id, string folder, IReadOnlyCollection<string> capabilities, bool isBuiltIn) : IPluginContext
    {
        public ExtensionRegistry Added { get; } = new();

        public Version HostApiVersion => PluginApi.Current;

        public string PluginId => id;

        public string PluginDirectory => folder;

        public void AddFormat(IOutputFormat format) => Add(Added._formats, format, format.Id, PluginCapabilities.Formats);

        public void AddColumn(ListColumn column) => Add(Added._columns, column, column.Id, PluginCapabilities.Views);

        public void AddView(ItemsView view) => Add(Added._views, view, view.Id, PluginCapabilities.Views);

        public void AddPanel(SidePanel panel) => Add(Added._panels, panel, panel.Id, PluginCapabilities.Views);

        public void AddChecksum(ChecksumAlgorithm algorithm) => Add(Added._checksums, algorithm, algorithm.Id, PluginCapabilities.Checksums);

        public void AddEncryption(IArchiveEncryption encryption) => Add(Added._encryptions, encryption, encryption.Id, PluginCapabilities.Encryption);

        private void Add<T>(List<T> list, T item, string itemId, string capability)
        {
            if (!capabilities.Contains(capability))
            {
                throw new PluginException($"'{itemId}' needs the capability '{capability}', which {PluginManifest.FileName} does not list.");
            }

            if (!isBuiltIn && !itemId.StartsWith(id + ".", StringComparison.Ordinal))
            {
                throw new PluginException($"The id '{itemId}' must start with '{id}.'.");
            }

            list.Add(item);
        }
    }
}