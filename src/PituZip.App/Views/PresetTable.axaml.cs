using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Views;

/// <summary>A preset as a line of the table.</summary>
/// <param name="preset">The preset.</param>
/// <param name="formats">The formats there are.</param>
public sealed class PresetRow(CompressPreset preset, IReadOnlyList<IOutputFormat> formats)
{
    /// <summary>The preset.</summary>
    public CompressPreset Preset => preset;

    /// <summary>Its name.</summary>
    public string Name => preset.Name;

    /// <summary>Extension of the format. That of a plugin can be gone.</summary>
    public string Format { get; } = formats.FirstOrDefault(f => f.Id == preset.Format)?.Extension ?? Tr.Get("presets.values.missingFormat", preset.Format);

    /// <summary>For sorting.</summary>
    public CompressionStrength Strength => preset.Strength;

    /// <summary>Name of the strength.</summary>
    public string Compression => NameOf(preset.Strength);

    /// <summary>Name of the method.</summary>
    public string Method => CompressDialog.NameOf(preset.Method);

    /// <summary>The other choices that are not the usual ones.</summary>
    public string More { get; } = string.Join(", ", new[]
    {
        preset.DictionaryMegabytes is { } dictionary ? Tr.Get("presets.values.dictionary", dictionary) : null,
        preset.Volumes.Length > 0 ? Tr.Get("presets.values.parts", preset.Volumes) : null,
        preset.Threads is { } threads ? Tr.Count("common.count.threads", threads) : null,
        preset.OuterEncryption ?? preset.Encryption,
        preset.EncryptNames ? Tr.Get("presets.values.namesHidden") : null,
        preset.Solid ? null : Tr.Get("presets.values.notSolid"),
        preset.SelfExtracting ? Tr.Get("presets.values.selfExtracting") : null,
        preset.Stamp != NameStamp.None ? Tr.Get("presets.values.dated") : null,
        preset.TestAfterCreate ? Tr.Get("presets.values.tested") : null,
        preset.Parameters.Length > 0 ? preset.Parameters : null,
    }.OfType<string>());

    internal static string NameOf(CompressionStrength strength) => strength switch
    {
        CompressionStrength.Store => Tr.Get("compression.levels.none"),
        CompressionStrength.Fastest => Tr.Get("compression.levels.fastest"),
        CompressionStrength.Fast => Tr.Get("compression.levels.fast"),
        CompressionStrength.Maximum => Tr.Get("compression.levels.maximum"),
        CompressionStrength.Ultra => Tr.Get("compression.levels.ultra"),
        _ => Tr.Get("compression.levels.normal"),
    };
}

/// <summary>All presets in a table, with buttons to add, change and remove them.</summary>
public sealed partial class PresetTable : UserControl
{
    private AppSettings? _settings;
    private ExtensionRegistry? _extensions;

    /// <summary>Creates the table. It is empty until <see cref="Show"/>.</summary>
    public PresetTable()
    {
        InitializeComponent();
        Table.SelectionChanged += (_, _) => UpdateButtons();
        Table.DoubleTapped += OnDoubleTapped;
        Table.AddHandler(KeyDownEvent, OnTableKeyDown, RoutingStrategies.Tunnel);
        UpdateButtons();
    }

    /// <summary>Fills the table and keeps it up to date.</summary>
    /// <param name="settings">Has the presets.</param>
    /// <param name="extensions">Has the formats.</param>
    public void Show(AppSettings settings, ExtensionRegistry extensions)
    {
        _settings = settings;
        _extensions = extensions;
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AppSettings.Presets))
            {
                Refresh();
            }
        }

        settings.PropertyChanged += OnChanged;
        DetachedFromVisualTree += (_, _) => settings.PropertyChanged -= OnChanged;
        Refresh();
    }

    private CompressPreset[] Selected => [.. Table.SelectedItems.OfType<PresetRow>().Select(r => r.Preset)];

    private void Refresh()
    {
        Table.ItemsSource = _settings!.Presets.Select(p => new PresetRow(p, _extensions!.Formats)).ToList();
        Table.SelectedItem = null;
        EmptyText.IsVisible = _settings.Presets.Count == 0;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        int count = Table.SelectedItems.Count;
        EditButton.IsEnabled = Selected is [var only] && _extensions?.Formats.Any(f => f.Id == only.Format) == true;
        DuplicateButton.IsEnabled = count == 1;
        RemoveButton.IsEnabled = count > 0;
    }

    private void Select(CompressPreset preset) =>
        Table.SelectedItem = ((IEnumerable<PresetRow>)Table.ItemsSource).FirstOrDefault(r => r.Preset == preset);

    private void OnNew(object? sender, RoutedEventArgs e) => _ = AskAsync(null);

    private void OnEdit(object? sender, RoutedEventArgs e) => _ = AskAsync(Selected[0]);

    /// <summary>Lets the user change a preset, or make a new one if there is none.</summary>
    private async Task AskAsync(CompressPreset? old)
    {
        if (_settings is null || TopLevel.GetTopLevel(this) is not Window window
            || await CompressDialog.ForPreset(old, _settings, _extensions!).ShowDialog<CompressPreset?>(window) is not { } preset)
        {
            return;
        }

        _settings.StorePresets([.. _settings.Presets.Where(p => p != old), preset]);
        Select(preset);
    }

    private void OnDuplicate(object? sender, RoutedEventArgs e)
    {
        CompressPreset original = Selected[0];
        string name = original.Name;
        for (int number = 2; _settings!.FindPreset(name) is not null; number++)
        {
            name = $"{original.Name} {number}";
        }

        CompressPreset copy = original with { Name = name };
        _settings.StorePresets([.. _settings.Presets, copy]);
        Select(copy);
    }

    private async void OnRemove(object? sender, RoutedEventArgs e)
    {
        CompressPreset[] selected = Selected;
        string what = selected is [var only] ? only.Name : Tr.Count("common.count.presets", selected.Length);
        if (selected.Length > 0 && TopLevel.GetTopLevel(this) is Window window
            && await new ConfirmDialog(Tr.Get("dialogs.removePresets.title"), Tr.Get("dialogs.removePresets.message", what), Tr.Get("common.actions.remove"), isDestructive: true).ShowDialog<bool>(window))
        {
            _settings!.StorePresets(_settings.Presets.Except(selected));
        }
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (EditButton.IsEnabled && (e.Source as Avalonia.Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true) is not null)
        {
            OnEdit(sender, e);
        }
    }

    private void OnTableKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Delete or Key.Back && RemoveButton.IsEnabled)
        {
            OnRemove(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && EditButton.IsEnabled)
        {
            // Otherwise the button of the dialog around it would be pressed.
            OnEdit(sender, e);
            e.Handled = true;
        }
    }
}