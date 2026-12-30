using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.Services;
using SevenZip.App.Services.Integration;

namespace SevenZip.App.Views;

/// <summary>A kind of archive on the page for integration.</summary>
/// <param name="State">Which app opens it.</param>
/// <param name="CanChange">Whether the user can change that.</param>
public sealed record FileTypeRow(TypeState State, bool CanChange)
{
    /// <summary>The extension with its dot.</summary>
    public string Name => "." + State.Type.Extension;

    /// <summary>True if this app opens it.</summary>
    public bool IsOn => State.IsThis;

    /// <summary>The app that opens it.</summary>
    public string App => State.App is { } app ? Tr.Get("settings.integration.types.opensIn", app) : Tr.Get("settings.integration.types.noApp");
}

/// <summary>The settings page for what the app does outside its window: file types, the file manager and the menu bar.</summary>
public sealed partial class IntegrationPage : UserControl
{
    private ISystemIntegration? _integration;
    private AppSettings? _settings;
    private IReadOnlyList<TypeState> _states = [];

    /// <summary>Creates an empty page. <see cref="Show"/> and <see cref="LoadAsync"/> fill it.</summary>
    public IntegrationPage() => InitializeComponent();

    /// <summary>The box for the icon, which the dialog connects to its setting.</summary>
    internal ComboBox MenuBarBox => IconBox;

    /// <summary>Connects the page.</summary>
    /// <param name="settings">Remembers the apps from before.</param>
    /// <param name="integration">Talks to the system.</param>
    internal void Show(AppSettings settings, ISystemIntegration integration)
    {
        _settings = settings;
        _integration = integration;
        IconHeader.Text = OperatingSystem.IsMacOS() ? Tr.Get("settings.integration.icon.menuBar") : Tr.Get("settings.integration.icon.notificationArea");
        MenuPanel.IsVisible = integration.HasContextMenu;
        TypesPanel.IsVisible = integration.CanSetApps;
        ObstacleText.Text = integration.Obstacle;
        ObstacleText.IsVisible = integration.Obstacle is not null;
        if (integration.HasContextMenu)
        {
            MenuSwitch.IsChecked = integration.IsInContextMenu;
            MenuSwitch.IsCheckedChanged += (_, _) => integration.IsInContextMenu = MenuSwitch.IsChecked == true;
        }
    }

    /// <summary>Asks the system which apps open the archives.</summary>
    internal async Task LoadAsync()
    {
        if (_integration is { CanSetApps: true } integration)
        {
            _states = await integration.ReadAsync();
            TypeList.ItemsSource = _states.Select(s => new FileTypeRow(s, integration.Obstacle is null)).ToList();
            AllButton.IsEnabled = integration.Obstacle is null && _states.Any(s => !s.IsThis);
        }
    }

    /// <summary>Gives kinds of archives to this app, or back to the one from before.</summary>
    internal async Task ChangeAsync(IEnumerable<TypeState> states, bool on)
    {
        var previous = new Dictionary<string, string>(_settings!.PreviousApps);
        bool worked = true;
        foreach (TypeState state in states.Where(s => s.IsThis != on))
        {
            string extension = state.Type.Extension;
            if (on && state.Id is { } old)
            {
                previous[extension] = old;
            }

            string? id = on ? _integration!.OwnId : previous.GetValueOrDefault(extension) ?? _integration!.UsualId;
            worked &= id is not null && await _integration!.SetAppAsync(state.Type, id);
        }

        _settings.PreviousApps = previous;
        ErrorText.IsVisible = !worked;
        await LoadAsync();
    }

    private async void OnTypeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: FileTypeRow row } box)
        {
            await ChangeAsync([row.State], box.IsChecked == true);
        }
    }

    private async void OnAll(object? sender, RoutedEventArgs e) => await ChangeAsync(_states, on: true);

    private void OnOpenSystemSettings(object? sender, RoutedEventArgs e) => _integration?.OpenSystemSettings();
}