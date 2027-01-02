using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.ViewModels;
using PituZip.App.Views;

namespace PituZip.App.Tests;

/// <summary>The places of the sidebar, and the widths and parts of the sidebars.</summary>
public sealed class PlacesTests : AppTestBase
{
    private PlaceBook CreateBook(params Place[] system) => new(Settings, Home, _ => system);

    private Place System(string id) => new(id, id.ToUpperInvariant(), Path.Combine(Home, id), PlaceKind.Documents);

    private string MakeFolder(params string[] names) => Directory.CreateDirectory(Path.Combine([Root, .. names])).FullName;

    private static string[] Ids(IEnumerable<Place> places) => [.. places.Select(p => p.Id)];

    [Fact]
    public void Places_can_be_hidden_added_and_moved_and_this_is_remembered()
    {
        string folder = MakeFolder("work");
        PlaceBook book = CreateBook(System("a"), System("b"), System("c"));
        book.Add(folder + Path.DirectorySeparatorChar);
        book.Add(folder);
        Assert.Equal(["a", "b", "c", folder], Ids(book.Shown));

        book.Remove(book.All[1]);
        Assert.Equal(["a", "c", folder], Ids(book.Shown));
        Assert.Equal(4, book.All.Count);

        // Past the hidden one, as the user does not see that.
        Assert.True(book.Move(book.Shown[1], -1, book.Shown));
        Assert.Equal(["c", "a", folder], Ids(book.Shown));
        Assert.False(book.Move(book.Shown[0], -1, book.Shown));

        var again = new PlaceBook(new AppSettings(SettingsPath), Home, _ => [System("a"), System("b"), System("c"), System("new")]);
        Assert.Equal(["c", "a", folder, "new"], Ids(again.Shown));

        book.Remove(book.Shown[2]);
        Assert.Empty(Settings.AddedPlaces);
        Assert.Equal(["c", "a"], Ids(book.Shown));
        book.Show(book.All.Single(p => p.Id == "b"), true);
        Assert.Equal(3, book.Shown.Count);
    }

    [Fact]
    public void A_disk_that_is_away_keeps_its_place()
    {
        Place[] disks = [System("a"), System("disk"), System("b")];
        var book = new PlaceBook(Settings, Home, _ => disks);
        book.Move(book.All[1], -1, book.All);
        disks = [System("a"), System("b")];
        book.Refresh();
        book.Move(book.All[1], -1, book.All);
        Assert.Equal(["b", "a"], Ids(book.Shown));
        disks = [System("a"), System("b"), System("disk")];
        book.Refresh();
        Assert.Contains("disk", Ids(book.Shown));
        Assert.Contains("disk", Settings.PlaceOrder);
    }

    [Fact]
    public void Each_system_has_its_own_places()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "These use paths of macOS and Linux.");
        string home = MakeFolder("user");
        MakeFolder("user", "Desktop");
        MakeFolder("user", "Downloads");
        MakeFolder("user", "Library", "Mobile Documents", "com~apple~CloudDocs");
        string volumes = MakeFolder("Volumes");
        MakeFolder("Volumes", "USB");
        MakeFolder("Volumes", "com.apple.TimeMachine.localsnapshots");
        Directory.CreateSymbolicLink(Path.Combine(volumes, "Macintosh HD"), "/");

        IReadOnlyList<Place> mac = SystemPlaces.OnMac(home, volumes);
        Assert.Equal([PlaceKind.Home, PlaceKind.Desktop, PlaceKind.Downloads, PlaceKind.Cloud], mac.Take(4).Select(p => p.Kind));
        Assert.Equal(["/", Path.Combine(volumes, "USB")], mac.Where(p => p.Kind == PlaceKind.Disk).Select(p => p.Path).Order());

        // Linux translates the names of the folders themselves.
        string downloads = MakeFolder("user", "Unduhan");
        MakeFolder("user", ".config");
        File.WriteAllText(Path.Combine(home, ".config", "user-dirs.dirs"), "# comment\nXDG_DOWNLOAD_DIR=\"$HOME/Unduhan\"\n");
        string stick = MakeFolder("media", "USB");
        IReadOnlyList<Place> linux = SystemPlaces.OnLinux(home, [Path.Combine(Root, "media"), Path.Combine(Root, "none")]);
        Assert.Equal(downloads, linux.Single(p => p.Kind == PlaceKind.Downloads).Path);
        Assert.Equal(["/", stick], linux.Where(p => p.Kind == PlaceKind.Disk).Select(p => p.Path).Order());
        Assert.DoesNotContain(linux, p => p.Kind == PlaceKind.Cloud);
    }

    [Fact]
    public async Task The_shown_folder_can_be_added_and_an_open_archive_stays_open()
    {
        await Start.NavigateAsync(MakeFolder("work"));
        Start.AddPlaceCommand.Execute(null);
        Place added = Start.Places.Single(p => p.IsAdded);
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        Assert.Null(Start.SelectedPlace);
        Start.MovePlaceUpCommand.Execute(added);
        Assert.False(Start.MovePlaceDownCommand.CanExecute(Start.Places[^1]));
        Start.RemovePlaceCommand.Execute(added);
        await Start.RefreshPlacesAsync();
        Assert.DoesNotContain(Start.Places, p => p.IsAdded);
        Assert.True(ViewModel.HasArchive);

        Dialogs.PathsToPick = [MakeFolder("x"), MakeFolder("y")];
        await ViewModel.AddPlacesCommand.ExecuteAsync(null);
        Assert.Equal(2, Start.Places.Count(p => p.IsAdded));
    }

    private (MainWindow Window, T Control) Show<T>(string name) where T : Control
    {
        ViewModel.ShowExplorerCommand.Execute(null);
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Update(window);
        return (window, window.FindControl<T>(name)!);
    }

    private static void Update(Window window)
    {
        for (int i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static Point Center(Visual control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void Drag(Window window, Control splitter, Vector by)
    {
        Point start = Center(splitter, window);
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + by / 2);
        window.MouseMove(start + by);
        window.MouseUp(start + by, MouseButton.Left);
        Update(window);
    }

    [AvaloniaFact]
    public void Sidebars_can_be_resized_and_keep_their_width()
    {
        (MainWindow window, Control places) = Show<Control>("PlacesView");
        Control details = window.FindControl<Control>("DetailsView")!;
        Assert.Equal((220, 280), (places.Bounds.Width, details.Bounds.Width));

        Drag(window, window.FindControl<Control>("PlacesSplitter")!, new Vector(60, 0));
        Assert.Equal(280, places.Bounds.Width, 1.0);
        Drag(window, window.FindControl<Control>("DetailsSplitter")!, new Vector(-50, 0));
        Assert.Equal(330, details.Bounds.Width, 1.0);
        var stored = new AppSettings(SettingsPath);
        Assert.Equal((280, 330), (Math.Round(stored.PlacesWidth), Math.Round(stored.DetailsWidth)));

        // Not past its limit, and less in a small window, where the list needs the room.
        Drag(window, window.FindControl<Control>("PlacesSplitter")!, new Vector(-400, 0));
        Assert.Equal(160, places.Bounds.Width, 1.0);
        Settings.PlacesWidth = 400;
        window.Width = window.MinWidth;
        Update(window);
        Assert.True(window.FindControl<Control>("DiskView")!.Bounds.Width >= 250);
        Assert.Equal(400, Settings.PlacesWidth);

        Settings.ShowPlaces = false;
        Update(window);
        Assert.Equal(12, window.FindControl<Control>("DiskView")!.TranslatePoint(default, window)!.Value.X, 2.0);
        window.Close();
    }

    [AvaloniaFact]
    public void Parts_of_the_sidebar_can_be_closed_and_resized()
    {
        (MainWindow window, PlacesPane pane) = Show<PlacesPane>("PlacesView");
        Control list = pane.FindControl<Control>("PlaceList")!;
        Control splitter = pane.FindControl<Control>("Splitter")!;
        RecentList recent = pane.FindControl<RecentList>("RecentView")!;
        double before = list.Bounds.Height;
        Drag(window, splitter, new Vector(0, 40));
        Assert.Equal(before + 40, pane.FindControl<Grid>("Sections")!.RowDefinitions[1].ActualHeight, 1.0);
        Assert.NotNull(new AppSettings(SettingsPath).PlacesHeight);

        window.MouseDown(Center(pane.FindControl<Control>("Toggle")!, window), MouseButton.Left);
        window.MouseUp(Center(pane.FindControl<Control>("Toggle")!, window), MouseButton.Left);
        Update(window);
        Assert.False(Settings.PlacesOpen);
        Assert.False(list.IsVisible || splitter.IsVisible);
        Assert.True(recent.FindControl<Control>("Body")!.IsVisible);

        Settings.PlacesOpen = true;
        Settings.RecentOpen = false;
        Update(window);
        Assert.False(recent.FindControl<Control>("Body")!.IsVisible);
        Assert.True(list.IsVisible && !splitter.IsVisible);

        // On the start page, the list is always there.
        ViewModel.ShowStartCommand.Execute(null);
        Update(window);
        RecentList onStart = window.GetVisualDescendants().OfType<RecentList>().Single(r => !r.CanCollapse);
        Assert.True(onStart.FindControl<Control>("Body")!.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_right_click_on_a_place_opens_a_menu_and_keeps_the_archive()
    {
        (MainWindow window, PlacesPane pane) = Show<PlacesPane>("PlacesView");
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        Update(window);
        ListBox list = pane.FindControl<ListBox>("PlaceList")!;
        bool asked = false;
        list.AddHandler(Control.ContextRequestedEvent, (_, _) => asked = true, handledEventsToo: true);
        Point point = Center(list.ContainerFromIndex(0)!, window);
        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        Update(window);
        Assert.True(asked);
        Assert.True(ViewModel.HasArchive);
        window.Close();
    }

    [AvaloniaFact]
    public void The_settings_manage_the_places()
    {
        PlaceBook book = CreateBook(System("a"), System("b"));
        Dialogs.PathsToPick = [MakeFolder("work")];
        var table = new PlaceTable();
        table.Show(book, Dialogs);
        Settings.PropertyChanged += (_, _) => table.Refresh();
        var window = new Window { Content = table, Width = 500, Height = 400 };
        window.Show();
        ItemsControl rows = table.FindControl<ItemsControl>("RowList")!;
        table.FindControl<Button>("AddButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Update(window);
        Assert.Equal(3, rows.ItemCount);
        PlaceRow last = rows.Items.Cast<PlaceRow>().Last();
        Assert.Equal((true, true, true, false), (last.Place.IsAdded, last.IsShown, last.CanMoveUp, last.CanMoveDown));
        window.Close();
    }
}