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
        DescriptionText.IsVisible = TrustNotice.IsVisible = FolderButton.IsVisible = PluginHost.CanLoadPlugins;
        UnsupportedNotice.IsVisible = !PluginHost.CanLoadPlugins;
        NoticeText.Text = Notice;
    }

    /// <summary>Who is responsible for plugins.</summary>
    internal static string Notice => Tr.Get("settings.plugins.notice.text");

    /// <summary>Lists the plugins.</summary>
    /// <param name="host">Knows the plugins.</param>
    /// <param name="dialogs">Opens the folder and reports problems.</param>
    internal void Show(PluginHost host, IDialogService dialogs)
    {
        _host = host;
        _dialogs = dialogs;
        ExtensionRegistry extensions = host.Extensions;
        FormatsText.Text = string.Join(", ", extensions.Formats.Select(f => f.Name));
        EncryptionText.Text = string.Join(", ", extensions.Encryptions.Select(e => e.Name));
        ChecksumsText.Text = string.Join(", ", extensions.Checksums.Select(c => c.Name));
        ColumnsText.Text = string.Join(", ", extensions.Columns.Select(c => c.Header));
        ShowPlugins();
    }

    private void ShowPlugins()
    {
        PluginRow[] rows = [.. _host!.Plugins.Select(CreateRow)];
        PluginList.ItemsSource = rows;
        EmptyText.IsVisible = rows.Length == 0 && PluginHost.CanLoadPlugins;
    }

    private PluginRow CreateRow(PluginInfo plugin)
    {
        if (plugin.Manifest is not { } manifest)
        {
            return new PluginRow(plugin, Tr.Get("settings.plugins.states.notLoaded", plugin.Message), null);
        }

        if (plugin.Status == PluginStatus.NotSupported)
        {
            return new PluginRow(plugin, Tr.Get("settings.plugins.states.notSupported"), null);
        }

        bool isEnabled = _host!.Policy.IsEnabled(manifest.Id);
        bool isTrusted = plugin.Hash is not null && _host.Policy.IsTrusted(manifest.Id, plugin.Hash);
        string by = manifest.Author is null ? string.Empty : " " + Tr.Get("settings.plugins.author", manifest.Author);
        return plugin.Status switch
        {
            _ when !isEnabled => new PluginRow(plugin, Tr.Get("settings.plugins.states.off") + by, Tr.Get("settings.plugins.buttons.on")),
            PluginStatus.Loaded => new PluginRow(plugin, Tr.Get("settings.plugins.states.inUse", string.Join(", ", manifest.Capabilities)) + by, Tr.Get("settings.plugins.buttons.off")),
            PluginStatus.Disabled => new PluginRow(plugin, Tr.Get("settings.plugins.states.willBeOn") + by, Tr.Get("settings.plugins.buttons.off")),
            PluginStatus.NeedsTrust when isTrusted => new PluginRow(plugin, Tr.Get("settings.plugins.states.willLoad") + by, Tr.Get("settings.plugins.buttons.off")),
            PluginStatus.NeedsTrust => new PluginRow(plugin, Tr.Get("settings.plugins.states.notLoadedBy", plugin.Message, by), Tr.Get("settings.plugins.buttons.trust")),
            _ => new PluginRow(plugin, Tr.Get("settings.plugins.states.notLoadedBy", plugin.Message, by), Tr.Get("settings.plugins.buttons.off")),
        };
    }

    /// <summary>What the user is asked before a plugin is trusted.</summary>
    internal static string TrustQuestion(PluginManifest manifest)
    {
        string passwords = manifest.Capabilities.Contains(PluginCapabilities.Encryption)
            ? " " + Tr.Get("dialogs.trustPlugin.passwords")
            : string.Empty;
        return Tr.Get("dialogs.trustPlugin.message", manifest.Name, passwords) + "\n\n" + Tr.Get("dialogs.trustPlugin.madeByOthers") + " " + Notice;
    }

    private async void OnAction(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not PluginRow { Plugin: { Manifest: { } manifest } plugin } row)
        {
            return;
        }

        if (row.Action == Tr.Get("settings.plugins.buttons.trust"))
        {
            var question = new ConfirmDialog(Tr.Get("dialogs.trustPlugin.title"), TrustQuestion(manifest), Tr.Get("dialogs.trustPlugin.button"));
            if (TopLevel.GetTopLevel(this) is not Window window || !await question.ShowDialog<bool>(window))
            {
                return;
            }

            _host!.Policy.Trust(manifest.Id, plugin.Hash!);
        }
        else
        {
            _host!.Policy.SetEnabled(manifest.Id, row.Action == Tr.Get("settings.plugins.buttons.on"));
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
            await _dialogs!.ShowMessageAsync(Tr.Get("errors.title"), error.Message);
        }
    }
}