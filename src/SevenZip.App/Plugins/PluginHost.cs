using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

using SevenZip.App.Services;
using SevenZip.Plugins;

namespace SevenZip.App.Plugins;

/// <summary>What happened to a plugin at startup.</summary>
public enum PluginStatus
{
    /// <summary>It is in use.</summary>
    Loaded,

    /// <summary>The user switched it off.</summary>
    Disabled,

    /// <summary>The user has not trusted it, or its files changed since.</summary>
    NeedsTrust,

    /// <summary>It cannot be used.</summary>
    Failed,

    /// <summary>This version of the app cannot load plugins.</summary>
    NotSupported,
}

/// <summary>A plugin that was found.</summary>
/// <param name="Folder">Its folder.</param>
/// <param name="Status">What happened to it.</param>
/// <param name="Message">The reason, if it is not in use.</param>
/// <param name="Manifest">Its description, if that could be read.</param>
/// <param name="Hash">Hash of its files, for <see cref="PluginPolicy.Trust"/>.</param>
public sealed record PluginInfo(string Folder, PluginStatus Status, string? Message = null, PluginManifest? Manifest = null, string? Hash = null);

/// <summary>
/// Finds and loads plugins: subfolders of the plugins folder with a plugin.json. Code only runs if the user trusted
/// exactly these files. A plugin that fails never stops the app or another plugin.
/// </summary>
public sealed class PluginHost
{
    private PluginHost(string folder, PluginPolicy policy, ExtensionRegistry extensions)
    {
        Folder = folder;
        Policy = policy;
        Extensions = extensions;
    }

    /// <summary>
    /// True if plugins can be loaded. The packaged app is compiled ahead of time, which makes it much smaller, but it cannot run
    /// code that is added later. Only a build with the .NET runtime can, such as "dotnet run -p:PublishAot=false".
    /// </summary>
    [FeatureGuard(typeof(RequiresDynamicCodeAttribute))]
    internal static bool CanLoadPlugins => RuntimeFeature.IsDynamicCodeSupported;

    /// <summary>Where plugins are installed.</summary>
    public string Folder { get; }

    /// <summary>The user's decisions. Changes apply at the next start.</summary>
    public PluginPolicy Policy { get; }

    /// <summary>What the built-in modules and the loaded plugins added.</summary>
    public ExtensionRegistry Extensions { get; }

    /// <summary>All plugins that were found, by folder name.</summary>
    public IReadOnlyList<PluginInfo> Plugins { get; private init; } = [];

    /// <summary>Loads the built-in modules and all trusted plugins.</summary>
    /// <param name="dataFolder">Holds the plugins folder and the user's decisions.</param>
    public static PluginHost Load(string dataFolder)
    {
        string folder = Path.Combine(dataFolder, "plugins");
        var policy = new PluginPolicy(Path.Combine(dataFolder, "plugin-policy.json"));
        var extensions = ExtensionRegistry.CreateBuiltIn();
        var plugins = new List<PluginInfo>();
        foreach (string candidate in FindFolders(folder))
        {
            plugins.Add(LoadOne(candidate, policy, extensions, plugins));
        }

        return new PluginHost(folder, policy, extensions) { Plugins = plugins };
    }

    private static string[] FindFolders(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateDirectories(folder).Where(d => File.Exists(Path.Combine(d, PluginManifest.FileName))).Order(StringComparer.Ordinal)]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Where code is left out, plugins are not loaded.")]
    private static PluginInfo LoadOne(string folder, PluginPolicy policy, ExtensionRegistry extensions, List<PluginInfo> others)
    {
        PluginManifest? manifest = null;
        string? hash = null;
        try
        {
            manifest = PluginManifest.Parse(File.ReadAllText(Path.Combine(folder, PluginManifest.FileName)));
            string id = manifest.Id;
            if (!CanLoadPlugins)
            {
                return new PluginInfo(folder, PluginStatus.NotSupported, null, manifest);
            }

            if (others.FirstOrDefault(p => p.Manifest?.Id == id) is { } other)
            {
                throw new PluginException($"The plugin in the folder '{Path.GetFileName(other.Folder)}' has the same id.");
            }

            if (!policy.IsEnabled(id))
            {
                return new PluginInfo(folder, PluginStatus.Disabled, "Switched off.", manifest);
            }

            hash = PluginPolicy.ComputeHash(folder);
            if (!policy.IsTrusted(id, hash))
            {
                return new PluginInfo(folder, PluginStatus.NeedsTrust,
                    policy.WasTrusted(id) ? "Its files have changed since you trusted it." : "You have not trusted it yet.", manifest, hash);
            }

            extensions.Add(CreatePlugin(folder, manifest), id, folder, [.. manifest.Capabilities]);
            return new PluginInfo(folder, PluginStatus.Loaded, null, manifest, hash);
        }
        catch (Exception e)
        {
            // Plugins are other people's code, so anything can be thrown here.
            Exception cause = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
            string message = cause is PluginException ? cause.Message : $"{cause.GetType().Name}: {cause.Message}";
            return new PluginInfo(folder, PluginStatus.Failed, message, manifest, hash);
        }
    }

    [RequiresUnreferencedCode("Plugins need the whole .NET library.")]
    [RequiresDynamicCode("Plugins are compiled while the app runs.")]
    private static IPituZipPlugin CreatePlugin(string folder, PluginManifest manifest)
    {
        string path = Path.Combine(folder, manifest.EntryAssembly);
        if (!File.Exists(path))
        {
            throw new PluginException($"{manifest.EntryAssembly} is missing.");
        }

        Assembly assembly = new LoadContext(manifest.Id, folder).LoadFromAssemblyPath(path);
        Type[] types = [.. assembly.GetExportedTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IPituZipPlugin)))];
        return types is [var type]
            ? (IPituZipPlugin)Activator.CreateInstance(type)!
            : throw new PluginException($"{manifest.EntryAssembly} must have exactly one public class that implements {nameof(IPituZipPlugin)}, not {types.Length}.");
    }

    /// <summary>
    /// Keeps a plugin's own libraries apart from those of the app and other plugins. What the app has itself always comes from
    /// the app, so that both sides mean the same types.
    /// </summary>
    [RequiresUnreferencedCode("Plugins need the whole .NET library.")]
    private sealed class LoadContext(string id, string folder) : AssemblyLoadContext("plugin:" + id)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string name = assemblyName.Name!;
            if (name.StartsWith("SevenZip.", StringComparison.Ordinal) || name == "Avalonia" || name.StartsWith("Avalonia.", StringComparison.Ordinal))
            {
                return null;
            }

            string path = Path.Combine(folder, name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            string prefix = OperatingSystem.IsWindows() ? "" : "lib";
            string extension = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
            string? path = new[] { unmanagedDllName, unmanagedDllName + extension, prefix + unmanagedDllName + extension }
                .Select(n => Path.Combine(folder, n)).FirstOrDefault(File.Exists);
            return path is null ? 0 : LoadUnmanagedDllFromPath(path);
        }
    }
}