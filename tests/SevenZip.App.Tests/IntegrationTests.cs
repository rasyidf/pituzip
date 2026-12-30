using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.App.Services.Integration;
using SevenZip.App.Views;

namespace SevenZip.App.Tests;

/// <summary>File types, the file manager, the menu bar and the command line.</summary>
public sealed class IntegrationTests : AppTestBase
{
    [AvaloniaFact]
    public async Task Types_go_to_this_app_and_back_to_the_one_from_before()
    {
        var system = new FakeSystem { Apps = { ["zip"] = "other", ["7z"] = null } };
        var page = new IntegrationPage { DataContext = Settings };
        page.Show(Settings, system);
        await page.LoadAsync();
        FileTypeRow[] Rows() => [.. ((IEnumerable<FileTypeRow>)page.FindControl<ItemsControl>("TypeList")!.ItemsSource!)];
        Assert.Equal([(".zip", "Opens in OTHER", false), (".7z", "No app yet", false)], Rows().Select(r => (r.Name, r.App, r.IsOn)));

        await page.ChangeAsync(Rows().Select(r => r.State), on: true);
        Assert.All(Rows(), r => Assert.True(r.IsOn));
        Assert.False(page.FindControl<Button>("AllButton")!.IsEnabled);

        // Remembered, as the user may change it much later.
        Assert.Equal("other", new AppSettings(SettingsPath).PreviousApps["zip"]);
        await page.ChangeAsync(Rows().Select(r => r.State), on: false);
        Assert.Equal(("other", "usual"), (system.Apps["zip"], system.Apps["7z"]));
        Assert.False(page.FindControl<TextBlock>("ErrorText")!.IsVisible);

        system.Refuses = true;
        await page.ChangeAsync([Rows()[0].State], on: true);
        Assert.True(page.FindControl<TextBlock>("ErrorText")!.IsVisible);
        Assert.False(Rows()[0].IsOn);
    }

    [AvaloniaFact]
    public async Task The_system_tells_which_apps_open_archives()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Needs macOS.");
        IReadOnlyList<TypeState> states = await SystemIntegration.Create().ReadAsync();
        Assert.Contains(states, s => s is { Type.Extension: "zip", App: not null, Id: not null });
    }

    [Fact]
    public void Windows_entries_start_the_app_with_the_file_and_can_all_be_removed()
    {
        const string App = @"C:\My Apps\PituZip.exe";
#pragma warning disable CA1416 // Only makes the list.
        var entries = WindowsIntegration.Entries(App).ToList();
        string[] removed = [.. WindowsIntegration.KeysToRemove()];
#pragma warning restore CA1416
        Assert.Equal(entries.Count, entries.Select(e => (e.Key, e.Name)).Distinct().Count());
        Assert.Contains((@"Software\Classes\PituZip.Archive\shell\open\command", null, $"\"{App}\" \"%1\""), entries);
        Assert.Contains((@"Software\Classes\Directory\shell\PituZip.Compress\command", null, $"\"{App}\" --compress \"%1\""), entries);
        Assert.All(entries.Where(e => !e.Key.EndsWith("OpenWithProgids") && !e.Key.EndsWith("RegisteredApplications")),
            e => Assert.Contains(removed, r => e.Key == r || e.Key.StartsWith(r + @"\")));

        // Nothing that other apps use goes too.
        Assert.All(removed, r => Assert.Contains("PituZip", r));
    }

    [Theory]
    [InlineData(StartAction.Open, "/a/x.zip", "/b")]
    [InlineData(StartAction.Compress, "--compress", "/a", "/b")]
    [InlineData(StartAction.ExtractHere, "--extract-here", "/a")]
    [InlineData(StartAction.ExtractToFolder, "--extract-to-folder", "/a")]
    [InlineData(StartAction.Open)]
    public void Reads_the_command_line(StartAction action, params string[] arguments)
    {
        StartRequest request = StartRequest.Parse(arguments);
        Assert.Equal(action, request.Action);
        Assert.Equal(arguments.Where(a => !a.StartsWith("--")).Select(Path.GetFullPath), request.Paths);
    }

    [Fact]
    public async Task Does_what_the_file_manager_asked_for()
    {
        File.Move(CreateZip("a.zip", ("x.txt", [1])), Path.Combine(Home, "a.zip"));
        string archive = Path.Combine(Home, "a.zip");
        await ViewModel.RunAsync(new StartRequest(StartAction.ExtractToFolder, [archive]));
        Assert.True(File.Exists(Path.Combine(Home, "a", "x.txt")));
        await ViewModel.RunAsync(new StartRequest(StartAction.ExtractHere, [archive]));
        Assert.True(File.Exists(Path.Combine(Home, "x.txt")));
        await ViewModel.RunAsync(new StartRequest(StartAction.Compress, [Path.Combine(Home, "x.txt")]));
        Assert.Equal(Path.Combine(Home, "x"), Dialogs.SuggestedArchive);
        await ViewModel.RunAsync(new StartRequest(StartAction.Compress, [Path.Combine(Home, "gone")]));
        Assert.EndsWith("does not exist.", Assert.Single(Dialogs.Messages));
        await ViewModel.RunAsync(new StartRequest(StartAction.Open, [archive]));
        Assert.True(ViewModel.HasArchive);
    }

    [AvaloniaFact]
    public void The_icon_can_stay_or_never_come()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        var presenter = new ProgressPresenter(window, ViewModel);
        string[] Menu() => [.. presenter.Icon.Menu!.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header!)];
        Assert.False(presenter.Icon.IsVisible);
        Settings.MenuBarIcon = MenuBarIcon.Always;
        Assert.True(presenter.Icon.IsVisible);
        Assert.Equal(["Show PituZip", "Open…", "New Archive from Files…", "Quit PituZip"], Menu());
        Settings.MenuBarIcon = MenuBarIcon.Never;
        Assert.False(presenter.Icon.IsVisible);
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class FakeSystem : ISystemIntegration
    {
        public Dictionary<string, string?> Apps { get; } = [];

        public bool Refuses { get; set; }

        public string? Obstacle => null;

        public bool CanSetApps => true;

        public bool HasContextMenu => false;

        public bool IsInContextMenu { get; set; }

        public string OwnId => "own";

        public string? UsualId => "usual";

        public Task<IReadOnlyList<TypeState>> ReadAsync() => Task.FromResult<IReadOnlyList<TypeState>>(
            [.. Apps.Select(a => new TypeState(new ArchiveType(a.Key), a.Value?.ToUpperInvariant(), a.Value, a.Value == OwnId))]);

        public Task<bool> SetAppAsync(ArchiveType type, string id)
        {
            Apps[type.Extension] = Refuses ? Apps[type.Extension] : id;
            return Task.FromResult(!Refuses);
        }

        public void OpenSystemSettings() { }
    }
}