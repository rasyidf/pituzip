using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;

namespace PituZip.App.Tests;

public sealed class StartPageTests : AppTestBase
{
    private string AddFile(string relativePath, string content = "x")
    {
        // The full path has the separators of the system, like the paths in the list.
        string path = Path.GetFullPath(Path.Combine(Home, relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private DiskItem Item(string name) => Start.Items.Single(i => i.Name == name);

    [Fact]
    public async Task Lists_folders_first_and_hides_hidden_files()
    {
        AddFile("b.txt");
        AddFile("A.zip");
        AddFile("zoo/inner.txt");

        // Windows needs the attribute. Elsewhere the dot is enough, and setting it does nothing.
        File.SetAttributes(AddFile(".secret"), FileAttributes.Hidden);
        await Start.RefreshAsync();
        Assert.Equal(["zoo", "A.zip", "b.txt"], Start.Items.Select(i => i.Name));
        Assert.True(Item("A.zip").IsArchive);
        Assert.True(Item("b.txt").IsPlainFile);
        Assert.Null(Item("zoo").Size);
    }

    [AvaloniaFact]
    public async Task Shows_the_file_even_if_a_refresh_starts_meanwhile()
    {
        string file = AddFile("a/b.txt");
        for (int i = 0; i < 50; i++)
        {
            Task show = Start.ShowFileAsync(file);
            Task refresh = Start.RefreshAsync();
            await show;
            Assert.Equal(file, Start.ItemToShow?.Path);
            await refresh;
        }
    }

    [Fact]
    public async Task Browses_into_folders_and_back_up()
    {
        AddFile("a/b/c.txt");
        await Start.RefreshAsync();
        Assert.Equal("Home", Assert.Single(Start.Breadcrumbs).Name);
        await ViewModel.OpenDiskItemCommand.ExecuteAsync(Item("a"));
        await ViewModel.OpenDiskItemCommand.ExecuteAsync(Item("b"));
        Assert.Equal(["Home", "a", "b"], Start.Breadcrumbs.Select(b => b.Name));
        Assert.Null(Start.SelectedPlace);
        await Start.UpCommand.ExecuteAsync(null);
        Assert.Equal("b", Assert.Single(Start.Items).Name);

        await Start.NavigateAsync(Home);
        Assert.Equal("Home", Start.SelectedPlace!.Name);
        await Start.UpCommand.ExecuteAsync(null);
        Assert.Contains(Start.Items, i => i.Path == Home);
        await Start.NavigateAsync(Path.GetPathRoot(Home)!);
        Assert.False(Start.UpCommand.CanExecute(null));
        Assert.Equal("Computer", Assert.Single(Start.Breadcrumbs).Name);
    }

    [Fact]
    public async Task Explains_empty_missing_and_forbidden_folders()
    {
        await Start.RefreshAsync();
        Assert.Contains("empty", Start.Message);
        await Start.NavigateAsync(Path.Combine(Home, "missing"));
        Assert.Contains("cannot be read", Start.Message);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string locked = Directory.CreateDirectory(Path.Combine(Home, "locked")).FullName;
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            await Start.NavigateAsync(locked);
            Assert.Contains("access to this folder", Start.Message);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task The_last_chosen_folder_wins()
    {
        AddFile("a/1.txt");
        AddFile("b/2.txt");
        Task first = Start.NavigateAsync(Path.Combine(Home, "a"));
        Task second = Start.NavigateAsync(Path.Combine(Home, "b"));
        await Task.WhenAll(first, second);
        Assert.Equal("2.txt", Assert.Single(Start.Items).Name);
    }

    [Fact]
    public async Task Refreshing_keeps_the_selection_unless_files_changed()
    {
        AddFile("a.txt");
        await Start.RefreshAsync();
        Start.SelectedItems = [Item("a.txt")];
        await Start.RefreshAsync();
        Assert.Single(Start.SelectedItems);
        AddFile("b.txt");
        await Start.RefreshAsync();
        Assert.Equal(2, Start.Items.Count);
        Assert.Empty(Start.SelectedItems);
    }

    [Fact]
    public async Task Opens_an_archive_remembers_it_and_comes_back()
    {
        string archive = Path.Combine(Home, "photos.7z");
        File.Copy(Fixture("plain.7z"), archive);
        await Start.RefreshAsync();
        Assert.False(ViewModel.IsStatusVisible);
        await ViewModel.OpenDiskItemCommand.ExecuteAsync(Item("photos.7z"));
        Assert.True(ViewModel.HasArchive);

        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.False(ViewModel.HasArchive);
        Assert.Equal(("", "1 item"), (ViewModel.Status, ViewModel.StatusText));
        Assert.Empty(ViewModel.StatusFacts);
        Assert.Equal("PituZip", ViewModel.Title);
        RecentArchive recent = Assert.Single(CreateStartPage().Recent);
        Assert.Equal(("photos.7z", "~"), (recent.Name, recent.Folder));

        await ViewModel.OpenRecentCommand.ExecuteAsync(recent);
        Assert.True(ViewModel.HasArchive);
    }

    [Fact]
    public async Task Missing_recent_archives_are_only_removed_after_asking()
    {
        Start.AddRecent(Path.Combine(Home, "gone.7z"));
        Dialogs.Confirm = false;
        await ViewModel.OpenRecentCommand.ExecuteAsync(Start.Recent[0]);
        Assert.Contains("gone.7z", Assert.Single(Dialogs.Confirmations));
        Assert.True(Start.HasRecent);
        Dialogs.Confirm = true;
        await ViewModel.OpenRecentCommand.ExecuteAsync(Start.Recent[0]);
        Assert.False(Start.HasRecent);
    }

    [Fact]
    public void Recent_list_is_limited_ordered_and_survives_a_damaged_file()
    {
        var recent = new RecentFiles(RecentPath);
        string[] paths = [.. Enumerable.Range(0, 10).Select(i => Path.Combine(Home, $"{i}.7z"))];
        foreach (string path in paths)
        {
            recent.Add(path);
        }

        recent.Add(paths[5]);
        Assert.Equal(RecentFiles.Limit, recent.Paths.Count);
        Assert.Equal([paths[5], paths[9], paths[8]], new RecentFiles(RecentPath).Paths.Take(3));
        File.WriteAllText(RecentPath, "{ not a list");
        Assert.Empty(new RecentFiles(RecentPath).Paths);
        File.WriteAllText(RecentPath, """[null, "relative.7z"]""");
        Assert.Empty(new RecentFiles(RecentPath).Paths);
    }

    [Fact]
    public async Task Compresses_the_selection()
    {
        AddFile("a.txt");
        AddFile("docs/b.txt");
        await Start.RefreshAsync();
        Start.SelectedItems = Start.Items;
        Assert.Equal("Compress (2)…", Start.CompressLabel);
        string target = Path.Combine(Home, "new.zip");
        Dialogs.Compress = new CompressRequest(target, "zip", Engine.CompressionStrength.Fast, null, false);
        await ViewModel.CompressSelectedCommand.ExecuteAsync(null);
        Assert.StartsWith("new.zip", ViewModel.Title);
        Assert.Equal(["docs", "a.txt"], ViewModel.Items.Select(i => i.Name));

        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.Contains(Start.Items, i => i.Name == "new.zip");
    }

    [AvaloniaFact]
    public async Task Works_with_the_keyboard()
    {
        AddFile("sub/inner.txt");
        File.Copy(Fixture("plain.7z"), Path.Combine(Home, "photos.7z"));
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await WaitAsync(() => Start.Items.Count == 2);
        ViewModel.ShowExplorerCommand.Execute(null);
        window.UpdateLayout();
        DiskList page = window.FindControl<DiskList>("DiskView")!;
        DataGrid grid = page.FindControl<DataGrid>("DiskGrid")!;
        Button compress = window.FindControl<Ribbon>("RibbonView")!.FindControl<Button>("CompressButton")!;
        Assert.False(compress.IsEffectivelyEnabled);

        grid.Focus();
        grid.SelectedItem = Item("sub");
        Assert.True(compress.IsEffectivelyEnabled);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await WaitAsync(() => Start.Items is [{ Name: "inner.txt" }]);
        grid.Focus();
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        await WaitAsync(() => Start.Items.Count == 2);

        grid.SelectedItem = Item("photos.7z");
        grid.Focus();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await WaitAsync(() => ViewModel is { HasArchive: true, IsBusy: false });
        Assert.False(page.IsVisible);

        // And back out of the archive, to where it is.
        window.FindControl<DataGrid>("ItemsGrid")!.Focus();
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        await WaitAsync(() => grid.SelectedItem is DiskItem { Name: "photos.7z" });
        Assert.True(grid.IsKeyboardFocusWithin);
        window.Close();
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (int i = 0; i < 250 && !condition(); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
        Dispatcher.UIThread.RunJobs();
    }
}