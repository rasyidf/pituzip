using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.Plugins;
using SevenZip.App.Services;
using SevenZip.Plugins;

namespace SevenZip.App.Views;

/// <summary>A line of the plugins page.</summary>
/// <param name="Plugin">The plugin.</param>
/// <param name="Status">Its state for display.</param>
/// <param name="Action">Label of its button, or null for none.</param>
public sealed record PluginRow(PluginInfo Plugin, string Status, string? Action)
{
    /// <summary>Name and version.</summary>
    public string Name => Plugin.Manifest is { } manifest ? $"{manifest.Name} {manifest.Version}" : Path.GetFileName(Plugin.Folder);

    /// <summary>What it does, if it says so.</summary>
    public string? Description => Plugin.Manifest?.Description;
}

/// <summary>The settings page that lists the installed plugins, and lets the user trust them or switch them off.</summary>
public sealed partial class PluginsPage : UserControl
{
    private PluginHost? _host;
    private IDialogService? _dialogs;

    /// <summary>Creates an empty page. <see cref="Show"/> fills it.</summary>
    public PluginsPage()
    {
        InitializeComponent();
        NoticeText.Text = Notice;
    }

    /// <summary>Who is responsible for plugins.</summary>
    internal const string Notice = "The PituZip project does not own, check or endorse them, has no rights to them, and accepts no liability for "
        + "them, as far as the law allows. The author of a plugin is responsible for what it does, and for having the rights and licences it needs.";

    /// <summary>Lists the plugins.</summary>
    /// <param name="host">Knows the plugins.</param>
    /// <param name="dialogs">Opens the folder and reports problems.</param>
    internal void Show(PluginHost host, IDialogService dialogs)
    {
        _host = host;
        _dialogs = dialogs;
        ShowPlugins();
    }

    private void ShowPlugins()
    {
        PluginRow[] rows = [.. _host!.Plugins.Select(CreateRow)];
        PluginList.ItemsSource = rows;
        EmptyText.IsVisible = rows.Length == 0;
    }

    private PluginRow CreateRow(PluginInfo plugin)
    {
        if (plugin.Manifest is not { } manifest)
        {
            return new PluginRow(plugin, $"Not loaded. {plugin.Message}", null);
        }

        bool isEnabled = _host!.Policy.IsEnabled(manifest.Id);
        bool isTrusted = plugin.Hash is not null && _host.Policy.IsTrusted(manifest.Id, plugin.Hash);
        string by = manifest.Author is null ? string.Empty : $" By {manifest.Author}.";
        return plugin.Status switch
        {
            _ when !isEnabled => new PluginRow(plugin, "Switched off." + by, "Switch on"),
            PluginStatus.Loaded => new PluginRow(plugin, $"In use: {string.Join(", ", manifest.Capabilities)}." + by, "Switch off"),
            PluginStatus.Disabled => new PluginRow(plugin, "Will be switched on." + by, "Switch off"),
            PluginStatus.NeedsTrust when isTrusted => new PluginRow(plugin, "Will be loaded." + by, "Switch off"),
            PluginStatus.NeedsTrust => new PluginRow(plugin, $"Not loaded. {plugin.Message}{by}", "Trust…"),
            _ => new PluginRow(plugin, $"Not loaded. {plugin.Message}{by}", "Switch off"),
        };
    }

    /// <summary>What the user is asked before a plugin is trusted.</summary>
    internal static string TrustQuestion(PluginManifest manifest)
    {
        string passwords = manifest.Capabilities.Contains(PluginCapabilities.Encryption)
            ? " It also gets the passwords you enter for its encryption."
            : string.Empty;
        return $"{manifest.Name} can do everything you can do on this computer, such as reading and deleting your files.{passwords} Only trust it if you know where it comes from.\n\nPlugins are made by others. {Notice}";
    }

    private async void OnAction(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not PluginRow { Plugin: { Manifest: { } manifest } plugin } row)
        {
            return;
        }

        if (row.Action == "Trust…")
        {
            var question = new ConfirmDialog("Trust plugin", TrustQuestion(manifest), "Trust");
            if (TopLevel.GetTopLevel(this) is not Window window || !await question.ShowDialog<bool>(window))
            {
                return;
            }

            _host!.Policy.Trust(manifest.Id, plugin.Hash!);
        }
        else
        {
            _host!.Policy.SetEnabled(manifest.Id, row.Action == "Switch on");
        }

        RestartText.IsVisible = true;
        ShowPlugins();
    }

    private async void OnOpenFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_host!.Folder);
            await _dialogs!.OpenFolderAsync(_host.Folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await _dialogs!.ShowMessageAsync("Something went wrong", error.Message);
        }
    }
}