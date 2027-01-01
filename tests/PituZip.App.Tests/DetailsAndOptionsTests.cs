using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>Details sidebar, menus, remembered settings and the extra dialog options.</summary>
public sealed class DetailsAndOptionsTests : AppTestBase
{
    private string? Detail(string label) => ViewModel.Details.Rows.SingleOrDefault(r => r.Label == label)?.Value;

    [Fact]
    public async Task Details_follow_the_archive_and_the_selection()
    {
        string path = CreateZip("a.zip", ("docs/one.txt", new byte[2048]), ("docs/two.txt", new byte[10]), ("top.txt", []));
        await ViewModel.OpenPathAsync(path);
        Assert.True(ViewModel.Details.IsArchive);
        Assert.Equal("3 files, 1 folder", Detail("Contains"));
        Assert.Equal("None", Detail("Encryption"));

        ArchiveNode docs = ViewModel.Items.Single(i => i.Name == "docs");
        ViewModel.SelectedItems = [docs];
        Assert.True(ViewModel.Details.IsFolder);
        Assert.Equal("2 files", Detail("Contains"));

        ViewModel.NavigateCommand.Execute(docs);
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        Assert.Equal("one.txt", ViewModel.Details.Name);
        Assert.Equal("docs/one.txt", Detail("Path"));
        Assert.Matches("^[0-9A-F]{8}$", Detail("CRC-32"));
        Assert.StartsWith("2 KB", Detail("Size"));

        ViewModel.SelectedItems = ViewModel.Items;
        Assert.Equal("2 items", ViewModel.Details.Name);

        ViewModel.CloseCommand.Execute(null);
        Assert.Equal(Path.GetFileName(Root), ViewModel.Details.Name);
    }

    [Fact]
    public async Task Details_follow_the_file_browser()
    {
        File.WriteAllText(Path.Combine(Home, "a.zip"), "12345");
        Directory.CreateDirectory(Path.Combine(Home, "sub"));
        await Start.NavigateAsync(Home);
        Assert.Equal("1 file, 1 folder", Detail("Contains"));
        Start.SelectedItems = [Start.Items.Single(i => i.Name == "a.zip")];
        Assert.True(ViewModel.Details.IsArchive);
        Assert.Equal("ZIP file", ViewModel.Details.Kind);
        Assert.Equal(Home, Detail("Location"));

        await ViewModel.CopyPathCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Home, "a.zip"), Dialogs.Copied);
        await ViewModel.RevealCommand.ExecuteAsync(null);
        Assert.Equal([Path.Combine(Home, "a.zip")], Dialogs.Revealed);
    }

    [Fact]
    public void Settings_are_remembered_and_damaged_files_give_the_defaults()
    {
        Assert.True(Settings.ShowDetails);
        ViewModel.ToggleDetailsCommand.Execute(null);
        ViewModel.SetThemeCommand.Execute(AppTheme.Dark);
        Settings.Format = "zip";
        var loaded = new AppSettings(SettingsPath);
        Assert.False(loaded.ShowDetails);
        Assert.Equal(AppTheme.Dark, loaded.Theme);
        Assert.Equal("zip", loaded.Format);

        File.WriteAllText(SettingsPath, """{"Theme":99,"Strength":4,"Format":null,"Level":9}""");
        loaded = new AppSettings(SettingsPath);
        Assert.Equal((AppTheme.System, CompressionStrength.Normal, "7z"), (loaded.Theme, loaded.Strength, loaded.Format));
        File.WriteAllText(SettingsPath, "{");
        Assert.True(new AppSettings(SettingsPath).ShowDetails);
    }

    [AvaloniaFact]
    public async Task Hidden_files_can_be_shown()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A leading dot does not hide files on Windows.");
        File.WriteAllText(Path.Combine(Home, ".secret"), "x");
        await Start.NavigateAsync(Home);
        Assert.Empty(Start.Items);
        ViewModel.ToggleHiddenCommand.Execute(null);
        for (int i = 0; i < 100 && Start.Items.Count == 0; i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.Equal(".secret", Assert.Single(Start.Items).Name);
    }

    [Fact]
    public async Task Create_uses_the_extra_options()
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "in")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), new string('a', 5000));
        File.WriteAllText(Path.Combine(folder, ".DS_Store"), "x");
        string path = Path.Combine(Root, "new.7z");
        Dialogs.PathsToPick = [folder];
        Dialogs.Compress = new CompressRequest(path, "7z", CompressionStrength.Normal, null, false)
        {
            Method = CompressionMethod.Ppmd,
            Solid = false,
            Threads = 1,
            SkipSystemFiles = true,
            TestAfterCreate = true,
        };
        await ViewModel.NewFromFoldersCommand.ExecuteAsync(null);
        Assert.Equal("1 file, 1 folder", Detail("Contains"));
        Assert.Equal("PPMD", Detail("Method"));
        Assert.Contains("Tested", ViewModel.Status);
    }

    [Fact]
    public async Task Extract_opens_the_folder_when_asked()
    {
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip) { OpenFolder = true };
        await Start.NavigateAsync(Home);
        string path = Path.Combine(Home, "a.zip");
        File.Move(CreateZip("a.zip", ("x.txt", [1])), path);
        Start.SelectedItems = DiskItem.List(Home);
        await ViewModel.ExtractSelectedCommand.ExecuteAsync(null);
        Assert.Equal(["x.txt"], OutputFiles());
        Assert.Equal([Output], Dialogs.Revealed);
    }

    [AvaloniaFact]
    public async Task Compress_dialog_offers_matching_methods_and_remembers_choices()
    {
        Settings.Level = ControlLevel.Advanced;
        var owner = new Window();
        owner.Show();
        var dialog = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
        Task<CompressRequest?> result = dialog.ShowDialog<CompressRequest?>(owner);
        ComboBox format = dialog.FindControl<ComboBox>("FormatBox")!;
        ComboBox method = dialog.FindControl<ComboBox>("MethodBox")!;
        ComboBox dictionary = dialog.FindControl<ComboBox>("DictionaryBox")!;
        Assert.True(dictionary.IsEnabled);
        method.SelectedIndex = 3;
        Assert.False(dictionary.IsEnabled);

        format.SelectedIndex = 1;
        Assert.Equal(0, method.SelectedIndex);
        Assert.False(dialog.FindControl<Control>("SolidBox")!.IsVisible);
        method.SelectedIndex = 4;
        dictionary.SelectedIndex = 3;
        dialog.FindControl<CheckBox>("SkipSystemFilesBox")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        CompressRequest request = (await result)!;
        Assert.Equal(("zip", CompressionMethod.Lzma, (int?)4, true),
            (request.Format, request.Method, request.DictionaryMegabytes, request.SkipSystemFiles));
        Assert.Equal("zip", Settings.Format);
        Assert.True(new AppSettings(SettingsPath).SkipSystemFiles);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Sidebar_and_shortcuts_work_in_the_window()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        Dispatcher.UIThread.RunJobs();
        Control details = window.FindControl<Control>("DetailsView")!;
        Assert.True(details.IsEffectivelyVisible);

        RawInputModifiers command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.KeyPressQwerty(PhysicalKey.I, command);
        Dispatcher.UIThread.RunJobs();
        Assert.False(details.IsEffectivelyVisible);

        window.SelectAll();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ViewModel.Items.Count, ViewModel.SelectedItems.Count);
        window.KeyPressQwerty(PhysicalKey.W, command);
        Assert.False(ViewModel.HasArchive);
        window.Close();
    }

    [AvaloniaFact]
    public void Native_menu_has_every_section_and_marks_settings()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS has the system menu bar.");
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        NativeMenu menu = NativeMenu.GetMenu(window)!;
        Assert.Equal(["File", "Edit", "Archive", "View"], menu.Items.OfType<NativeMenuItem>().Select(i => i.Header));
        NativeMenuItem Sidebar() => menu.Items.OfType<NativeMenuItem>().Last().Menu!.Items.OfType<NativeMenuItem>().First();
        Assert.True(Sidebar().IsChecked);
        ViewModel.ToggleDetailsCommand.Execute(null);
        Assert.False(Sidebar().IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void Dialog_controls_on_one_row_line_up()
    {
        var dialog = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
        dialog.Show();
        dialog.UpdateLayout();
        Control path = dialog.FindControl<Control>("PathBox")!;
        Control browse = ((Grid)path.Parent!).Children[1];
        Assert.Equal((path.Bounds.Top, path.Bounds.Bottom), (browse.Bounds.Top, browse.Bounds.Bottom));
        Assert.Equal(path.Bounds.Height, dialog.FindControl<Control>("FormatBox")!.Bounds.Height);
        dialog.Close();
    }
}