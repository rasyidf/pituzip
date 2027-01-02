using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>The switch between the start page and the explorer, the shared path, the ribbon and the settings.</summary>
public sealed class ExplorerTests : AppTestBase
{
    private string CopyToHome(string folder = "")
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(Home, folder)).FullName, "photos.7z");
        File.Copy(Fixture("plain.7z"), path);
        return path;
    }

    [Fact]
    public async Task Opening_an_archive_shows_the_explorer_and_the_start_page_keeps_it_open()
    {
        Assert.False(ViewModel.IsExplorer);
        await ViewModel.OpenPathAsync(CopyToHome());
        Assert.True(ViewModel.IsArchiveShown);

        ViewModel.ShowStartCommand.Execute(null);
        Assert.True(ViewModel.HasArchive);
        Assert.False(ViewModel.IsArchiveShown);
        Assert.Equal("photos.7z is open", ViewModel.OpenArchiveText);

        // Nothing may change an archive that is not shown.
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        Assert.False(ViewModel.CanEdit);
        Assert.False(ViewModel.DeleteCommand.CanExecute(null));
        Assert.False(ViewModel.ExtractHereCommand.CanExecute(null));
        Assert.Equal("Create a new archive", ViewModel.DropActionText);

        ViewModel.ShowExplorerCommand.Execute(null);
        Assert.True(ViewModel.DeleteCommand.CanExecute(null));
        Assert.True(ViewModel.ExtractHereCommand.CanExecute(null));
    }

    [Fact]
    public async Task One_path_leads_through_the_disk_and_the_archive()
    {
        string archive = CopyToHome("trip");
        await ViewModel.OpenPathAsync(archive);
        ViewModel.NavigateCommand.Execute(ViewModel.Items[0]);
        Assert.Equal(["Home", "trip", "photos.7z", "docs"], ViewModel.Address.Select(a => a.Name));
        Assert.Equal([true, false, false, false], ViewModel.Address.Select(a => a.IsFirst));

        await ViewModel.GoToCommand.ExecuteAsync(ViewModel.Address[2]);
        Assert.Null(ViewModel.CurrentFolder!.Parent);

        // Up from the top of the archive leads to its folder, with the archive selected.
        await ViewModel.GoUpCommand.ExecuteAsync(null);
        Assert.True(ViewModel.IsDiskShown);
        Assert.Equal(Path.GetDirectoryName(archive), Start.CurrentPath);
        Assert.Equal(archive, Start.ItemToShow!.Path);
        await ViewModel.GoUpCommand.ExecuteAsync(null);
        Assert.Equal(Home, Start.CurrentPath);

        await ViewModel.OpenPathAsync(archive);
        await ViewModel.GoToCommand.ExecuteAsync(ViewModel.Address[0]);
        Assert.False(ViewModel.HasArchive);
        Assert.Equal("Home", Assert.Single(ViewModel.Address).Name);
    }

    [Fact]
    public async Task Choosing_a_place_leaves_the_archive_even_if_it_was_shown_before()
    {
        string archive = CopyToHome();
        await Start.RefreshAsync();
        await ViewModel.OpenPathAsync(archive);
        Assert.Null(Start.SelectedPlace);
        Start.SelectedPlace = Start.Places[0];
        Assert.True(ViewModel.IsDiskShown);
        Assert.Equal(Home, Start.CurrentPath);
    }

    [Fact]
    public async Task Extract_and_test_work_on_files_selected_on_disk()
    {
        CopyToHome();
        await Start.RefreshAsync();
        ViewModel.ShowExplorerCommand.Execute(null);
        Assert.False(ViewModel.ExtractHereCommand.CanExecute(null));
        Start.SelectedItems = Start.Items;
        Assert.True(ViewModel.ExtractHereCommand.CanExecute(null));
        await ViewModel.TestHereCommand.ExecuteAsync(null);
        Assert.Contains("Tested 1 archive", ViewModel.Status);
        Assert.True(ViewModel.IsDiskShown);

        Start.SelectedItems = Start.Items;
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await ViewModel.ExtractHereCommand.ExecuteAsync(null);
        Assert.NotEmpty(OutputFiles());
    }

    [Theory]
    [InlineData(StartupView.LastUsed, true, true)]
    [InlineData(StartupView.LastUsed, false, false)]
    [InlineData(StartupView.Start, true, false)]
    [InlineData(StartupView.Explorer, false, true)]
    public void The_first_view_follows_the_settings(StartupView startup, bool usedExplorer, bool expected)
    {
        Settings.Startup = startup;
        (usedExplorer ? ViewModel.ShowExplorerCommand : ViewModel.ShowStartCommand).Execute(null);
        var settings = new AppSettings(SettingsPath);
        using var next = new ViewModels.MainWindowViewModel(Dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()), CreateStartPage(), settings);
        Assert.Equal(expected, next.IsExplorer);
    }

    [AvaloniaFact]
    public async Task The_window_shows_one_view_and_one_tab_at_a_time()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        T Find<T>(string name) where T : Control => ribbon.FindControl<T>(name)!;
        Control start = window.FindControl<Control>("StartView")!;
        Control disk = window.FindControl<Control>("DiskView")!;
        Control items = window.FindControl<Control>("ItemsGrid")!;
        Assert.Equal((true, false, false), (start.IsEffectivelyVisible, disk.IsEffectivelyVisible, items.IsEffectivelyVisible));
        Assert.False(Find<Control>("CommandRow").IsVisible);

        ViewModel.ShowExplorerCommand.Execute(null);
        Assert.Equal((false, true, false), (start.IsEffectivelyVisible, disk.IsEffectivelyVisible, items.IsEffectivelyVisible));
        Assert.True(Find<RadioButton>("HomeTab").IsChecked);
        Assert.True(Find<Control>("CompressButton").IsEffectivelyVisible);

        await ViewModel.OpenPathAsync(CopyToHome());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((false, false, true), (start.IsEffectivelyVisible, disk.IsEffectivelyVisible, items.IsEffectivelyVisible));
        Assert.False(Find<Control>("CompressButton").IsEffectivelyVisible);
        Assert.True(Find<Control>("ArchiveAddButton").IsEffectivelyVisible);
        Find<RadioButton>("HomeTab").IsChecked = true;
        Assert.True(Find<Control>("AddButton").IsEffectivelyVisible);

        Find<RadioButton>("ViewTab").IsChecked = true;
        Assert.False(Find<Control>("HomeCommands").IsVisible);
        Assert.True(Find<Control>("ViewCommands").IsVisible);
        Find<ToggleButton>("PlacesToggle").IsChecked = false;
        Assert.False(window.FindControl<Control>("PlacesView")!.IsVisible);
        Assert.False(new AppSettings(SettingsPath).ShowPlaces);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_start_tab_shows_the_start_page_and_the_others_the_explorer()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        void Click(string name)
        {
            RadioButton tab = ribbon.FindControl<RadioButton>(name)!;
            window.UpdateLayout();
            Point center = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), window)!.Value;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        string Checked() => Assert.Single(new[] { "StartTab", "HomeTab", "ArchiveTab", "ViewTab" },
            n => ribbon.FindControl<RadioButton>(n)!.IsChecked == true);

        Assert.Equal("StartTab", Checked());
        Click("ViewTab");
        Assert.Equal(("ViewTab", true), (Checked(), ViewModel.IsExplorer));
        Click("StartTab");
        Assert.Equal(("StartTab", false), (Checked(), ViewModel.IsExplorer));
        Assert.False(ribbon.FindControl<Control>("CommandRow")!.IsVisible);

        // Opening an archive leaves the start page by itself, for the tab of the archive.
        string archive = CopyToHome();
        await ViewModel.OpenPathAsync(archive);
        Assert.Equal(("ArchiveTab", true), (Checked(), ViewModel.IsExplorer));
        ViewModel.ShowStartCommand.Execute(null);
        Assert.Equal("StartTab", Checked());
        ViewModel.ShowExplorerCommand.Execute(null);
        Assert.Equal("ArchiveTab", Checked());

        // The user's choice stays while going through folders and after an edit.
        Click("HomeTab");
        ViewModel.NavigateCommand.Execute(ViewModel.Items.First(i => i.IsDirectory));
        Assert.Equal("HomeTab", Checked());
        string added = Path.Combine(Root, "added.txt");
        File.WriteAllText(added, "x");
        await ViewModel.AddOrCompressAsync([added]);
        Assert.Contains(ViewModel.Items, i => i.Name == "added.txt");
        Assert.Equal("HomeTab", Checked());

        // Without an archive, its tab makes way for Home. Another tab stays.
        Click("ArchiveTab");
        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.Equal("HomeTab", Checked());
        await ViewModel.OpenPathAsync(archive);
        Click("ViewTab");
        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.Equal("ViewTab", Checked());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Some_buttons_lose_their_label_in_a_small_window()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await ViewModel.OpenPathAsync(CopyToHome());

        // Letters are wider here than in a real font.
        window.Width = 1800;
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        bool HasLabel(string name)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            return ribbon.FindControl<Button>(name)!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Length > 2);
        }

        Assert.True(HasLabel("RenameButton"));
        window.Width = window.MinWidth;
        Assert.False(HasLabel("RenameButton"));
        Assert.True(HasLabel("ArchiveExtractButton"));
        window.Width = 1800;
        Assert.True(HasLabel("RenameButton"));
        window.Close();
    }

    [AvaloniaFact]
    public void The_theme_button_changes_between_light_and_dark()
    {
        var window = new MainWindow { DataContext = ViewModel, RequestedThemeVariant = ThemeVariant.Light };
        window.Show();
        Button button = window.FindControl<Ribbon>("RibbonView")!.FindControl<Button>("ThemeButton")!;
        Assert.Equal("Use dark mode", ToolTip.GetTip(button));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(AppTheme.Dark, new AppSettings(SettingsPath).Theme);

        // The app applies the setting; here the test does.
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.Equal("Use light mode", ToolTip.GetTip(button));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(AppTheme.Light, new AppSettings(SettingsPath).Theme);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("HomeTab", "NewButton", "From files…")]
    [InlineData("ArchiveTab", "ChecksumButton", "All…")]
    [InlineData("ViewTab", "ColumnsButton", "CRC-32")]
    public void Dropdown_buttons_open_a_filled_menu_every_time(string tab, string name, string expected)
    {
        ViewModel.ShowExplorerCommand.Execute(null);
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        ribbon.FindControl<RadioButton>(tab)!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        DropDownButton button = ribbon.FindControl<DropDownButton>(name)!;
        Point center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        var flyout = (MenuFlyout)button.Flyout!;
        for (int i = 0; i < 2; i++)
        {
            // The items have to be there before it opens: the system gives an empty menu no size, and it keeps that.
            Assert.Contains(expected, (flyout.ItemsSource ?? flyout.Items).OfType<MenuItem>().Select(m => m.Header));
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(flyout.IsOpen);
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();
        }

        window.Close();
    }

    [AvaloniaFact]
    public void Clicking_a_dropdown_item_runs_it()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        ViewModel.ShowExplorerCommand.Execute(null);
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        ribbon.FindControl<RadioButton>("ViewTab")!.IsChecked = true;
        window.UpdateLayout();
        ListColumn crc = ViewModel.Extensions.Columns.Single(c => c.Id == "crc");
        var flyout = (MenuFlyout)ribbon.FindControl<DropDownButton>("ColumnsButton")!.Flyout!;
        flyout.ShowAt(ribbon.FindControl<DropDownButton>("ColumnsButton")!);
        Dispatcher.UIThread.RunJobs();

        MenuItem item = flyout.ItemsSource!.OfType<MenuItem>().Single(m => ReferenceEquals(m.CommandParameter, crc));
        TopLevel menu = TopLevel.GetTopLevel(item)!;
        Point center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), menu)!.Value;
        menu.MouseMove(center);
        menu.MouseDown(center, MouseButton.Left);
        menu.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(ViewModel.IsColumnShown(crc));
        Assert.True(flyout.IsOpen);
        window.Close();
    }

    [AvaloniaFact]
    public void Dropdown_marks_follow_the_settings()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        bool IsChecked(string button, object parameter) => ((MenuFlyout)ribbon.FindControl<DropDownButton>(button)!.Flyout!)
            .ItemsSource!.OfType<MenuItem>().Single(m => m.CommandParameter == parameter).IsChecked;
        ListColumn crc = ViewModel.Extensions.Columns.Single(c => c.Id == "crc");
        Assert.False(IsChecked("ColumnsButton", crc));
        ViewModel.ToggleColumnCommand.Execute(crc);
        Dispatcher.UIThread.RunJobs();
        Assert.True(IsChecked("ColumnsButton", crc));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Settings_apply_and_are_stored_at_once()
    {
        await ViewModel.OpenPathAsync(CopyToHome());
        Settings.Presets = [new CompressPreset("Small", "7z")];
        var dialog = new SettingsDialog(Settings, PluginHost.Load(Path.Combine(Root, "data")), Dialogs, SettingsPage.Create);
        dialog.Show();
        T Find<T>(string name) where T : Control => dialog.FindControl<T>(name)!;
        Assert.True(Find<Control>("CreatePage").IsVisible);
        Assert.False(Find<Control>("GeneralPage").IsVisible);

        // The list, the pages and the names in the code have to stay in the same order.
        Assert.Equal(Enum.GetValues<SettingsPage>().Length, Find<ListBox>("PageList").ItemCount);
        Assert.Equal(Enum.GetValues<SettingsPage>().Length, Find<Panel>("Pages").Children.Count);
        Find<ListBox>("PageList").SelectedIndex = (int)SettingsPage.Appearance;
        Assert.True(Find<Control>("AppearancePage").IsVisible);

        Find<ComboBox>("ThemeBox").SelectedIndex = 2;
        Find<ComboBox>("StrengthBox").SelectedIndex = 5;
        Find<ComboBox>("FormatBox").SelectedIndex = 1;
        Find<LevelPicker>("LevelBox").Level = ControlLevel.Advanced;
        Find<ComboBox>("ViewBox").SelectedIndex = ViewModel.Extensions.Views.ToList().FindIndex(v => v.Id == "flat");
        CheckBox crc = Find<WrapPanel>("ColumnList").Children.OfType<CheckBox>()
            .Single(c => Equals(c.Content, ViewModel.Extensions.Columns.Single(x => x.Id == "crc").Header));
        crc.IsChecked = true;

        // The open window follows.
        Assert.Equal("flat", ViewModel.CurrentView.Id);
        var stored = new AppSettings(SettingsPath);
        Assert.Equal((AppTheme.Dark, CompressionStrength.Ultra, ViewModel.Extensions.Formats[1].Id, ControlLevel.Advanced),
            (stored.Theme, stored.Strength, stored.Format, stored.Level));
        Assert.Contains("crc", stored.Columns!);
        Assert.Single(stored.Presets);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task The_settings_can_be_reset_while_they_are_open()
    {
        Settings.Presets = [new CompressPreset("Small", "7z")];
        var dialog = new SettingsDialog(Settings, PluginHost.Load(Path.Combine(Root, "data")), Dialogs, SettingsPage.Extract);
        dialog.Show();
        ComboBox overwrite = dialog.FindControl<ComboBox>("OverwriteBox")!;
        overwrite.SelectedIndex = 4;
        dialog.FindControl<ComboBox>("ExtractToBox")!.SelectedIndex = 1;
        dialog.FindControl<ComboBox>("OpenFilesBox")!.SelectedIndex = 1;
        dialog.FindControl<ToggleSwitch>("StatusSwitch")!.IsChecked = false;
        var stored = new AppSettings(SettingsPath);
        Assert.Equal((OverwriteMode.Ask, ExtractTarget.LastUsed, FileAction.DefaultApp, false),
            (stored.Overwrite, stored.ExtractTo, stored.OpenFilesWith, stored.ShowStatusBar));

        Button reset = dialog.FindControl<AboutPage>("AboutView")!.FindControl<Button>("ResetButton")!;
        Dialogs.Confirm = false;
        reset.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(4, overwrite.SelectedIndex);
        Dialogs.Confirm = true;
        reset.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Yield();
        Assert.Equal(0, overwrite.SelectedIndex);
        stored = new AppSettings(SettingsPath);
        Assert.Equal((OverwriteMode.Skip, ExtractTarget.BesideArchive, FileAction.Preview, true),
            (stored.Overwrite, stored.ExtractTo, stored.OpenFilesWith, stored.ShowStatusBar));
        Assert.Single(stored.Presets);
        dialog.Close();
    }

    [Fact]
    public async Task A_double_click_can_open_the_usual_app()
    {
        string file = Path.Combine(Home, "note.txt");
        await File.WriteAllTextAsync(file, "x", TestContext.Current.CancellationToken);
        await Start.NavigateAsync(Home);
        Settings.OpenFilesWith = FileAction.DefaultApp;
        await ViewModel.OpenDiskItemCommand.ExecuteAsync(Start.Items.Single(i => i.Path == file));
        Assert.Equal([file], Dialogs.OpenedFiles);

        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("inner.txt", [1])));
        await ViewModel.OpenItemCommand.ExecuteAsync(ViewModel.Items[0]);
        Assert.Equal("inner.txt", Path.GetFileName(Dialogs.OpenedFiles[1]));
    }

    [Fact]
    public async Task Extracting_can_go_where_it_went_last()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", [1])));
        Dialogs.Extract = new ExtractRequest(Path.Combine(Output, "a"), OverwriteMode.Skip);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Output, Settings.LastExtractFolder);

        await ViewModel.OpenPathAsync(CreateZip("b.zip", ("b.txt", [1])));
        Dialogs.Extract = null;
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Root, "b"), Dialogs.SuggestedDestination);
        Settings.ExtractTo = ExtractTarget.LastUsed;
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Output, "b"), Dialogs.SuggestedDestination);

        // A folder that is gone is no suggestion.
        Directory.Delete(Output, recursive: true);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Root, "b"), Dialogs.SuggestedDestination);
    }

    [Fact]
    public async Task Recent_archives_can_be_turned_off()
    {
        string archive = CreateZip("a.zip", ("a.txt", [1]));
        await ViewModel.OpenPathAsync(archive);
        Assert.Single(Start.Recent);
        Settings.RememberRecent = false;
        Assert.Empty(Start.Recent);
        await ViewModel.OpenPathAsync(archive);
        Assert.Empty(Start.Recent);
    }

    [Fact]
    public async Task Plugins_are_a_page_of_the_settings()
    {
        await ViewModel.ShowSettingsCommand.ExecuteAsync(SettingsPage.Plugins);
        Assert.Equal(SettingsPage.Plugins, Dialogs.ShownSettings);
        await ViewModel.ShowSettingsCommand.ExecuteAsync(null);
        Assert.Equal(SettingsPage.General, Dialogs.ShownSettings);
    }

    [AvaloniaFact]
    public void The_row_of_commands_has_the_same_height_for_each_tab()
    {
        ViewModel.ShowExplorerCommand.Execute(null);
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Ribbon ribbon = window.FindControl<Ribbon>("RibbonView")!;
        double[] heights = [.. new[] { "HomeTab", "ViewTab", "ArchiveTab" }.Select(name =>
        {
            ribbon.FindControl<RadioButton>(name)!.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            return ribbon.FindControl<Control>("CommandRow")!.Bounds.Height;
        })];
        Assert.Single(heights.Distinct());
        Assert.True(heights[0] > 0);
        window.Close();
    }

    [AvaloniaFact]
    public void The_menu_button_has_the_whole_menu_where_the_system_has_no_menu_bar()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        Button button = window.FindControl<Ribbon>("RibbonView")!.Menu;
        MainMenu.Attach(window, ViewModel, button, isSystemMenu: false);
        Assert.True(button.IsVisible);
        Assert.Equal(["File", "Edit", "Archive", "View", "-", "Settings…", "About PituZip", "-", "Exit"],
            Assert.IsType<MenuFlyout>(button.Flyout).ItemsSource!.Cast<Control>().Select(i => i is MenuItem item ? item.Header : "-"));
        window.Close();
    }

    [AvaloniaFact]
    public void The_about_page_says_who_made_the_app()
    {
        string? built = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyCopyrightAttribute>(typeof(AboutPage).Assembly)?.Copyright;
        string shown = new AboutPage().FindControl<SelectableTextBlock>("CopyrightText")!.Text!;
        foreach (string name in new[] { "Muhammad Fahmi Rasyid (rasyidf)", "BWDX Studio" })
        {
            Assert.Contains(name, shown);
            Assert.Contains(name, built);
        }
    }
}