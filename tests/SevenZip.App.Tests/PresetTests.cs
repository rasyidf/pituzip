using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;

using SevenZip.App.Services;
using SevenZip.App.Views;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Tests;

/// <summary>Named choices of the create dialog.</summary>
public sealed class PresetTests : AppTestBase
{
    private static readonly CompressPreset Full = new("Full", "7z")
    {
        Level = ControlLevel.Professional,
        Strength = CompressionStrength.Ultra,
        Method = CompressionMethod.Lzma2,
        DictionaryMegabytes = 64,
        WordSize = 128,
        SolidBlockMegabytes = 256,
        SortByType = true,
        Threads = 1,
        Volumes = "100 MB",
        EncryptNames = true,
        Parameters = "mtm=off",
        SkipSystemFiles = true,
        TestAfterCreate = true,
    };

    private static T Find<T>(Window dialog, string name) where T : Control => dialog.FindControl<T>(name)!;

    private CompressDialog Show()
    {
        var dialog = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
        dialog.Show();
        return dialog;
    }

    private static List<MenuItem> Menu(CompressDialog dialog) =>
        [.. ((MenuFlyout)Find<DropDownButton>(dialog, "PresetButton").Flyout!).Items.OfType<MenuItem>()];

    private static void Click(MenuItem item)
    {
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_preset_brings_back_all_choices_and_its_level()
    {
        Settings.Presets = [Full];
        CompressDialog dialog = Show();
        Click(Menu(dialog)[0]);

        Assert.Equal(ControlLevel.Professional, Settings.Level);
        Assert.Equal(Full, dialog.CreatePreset("Full"));
        Assert.Equal(Path.Combine(Root, "x.7z"), Find<TextBox>(dialog, "PathBox").Text);
        Assert.True(Find<Button>(dialog, "CreateButton").IsEnabled);
        dialog.Close();
    }

    [AvaloniaFact]
    public void A_preset_of_another_format_changes_the_extension_and_resets_the_rest()
    {
        Settings.Level = ControlLevel.Professional;
        CompressDialog dialog = Show();
        dialog.Apply(Full);
        var plain = new CompressPreset("Plain", "zip") { Level = ControlLevel.Professional, Encryption = "zipcrypto" };
        dialog.Apply(plain);
        Assert.Equal(Path.Combine(Root, "x.zip"), Find<TextBox>(dialog, "PathBox").Text);
        Assert.Equal(plain with { Encryption = null }, dialog.CreatePreset("Plain") with { Encryption = null });
        dialog.Apply(new CompressPreset("Age", "zip") { Level = ControlLevel.Professional, OuterEncryption = "age" });
        Assert.Equal("age", dialog.CreatePreset("Age").OuterEncryption);
        dialog.Close();
    }

    [AvaloniaFact]
    public void What_is_not_offered_here_becomes_automatic()
    {
        Settings.Presets = [Full with { Name = "Many", Threads = 4097, DictionaryMegabytes = 3 }, new("Gone_x", "no.such.format")];
        CompressDialog dialog = Show();
        List<MenuItem> menu = Menu(dialog);
        Assert.False(menu[1].IsEnabled);
        Assert.Equal("Gone__x", menu[1].Header);
        Click(menu[0]);
        CompressPreset now = dialog.CreatePreset("x");
        Assert.Null(now.Threads);
        Assert.Null(now.DictionaryMegabytes);
        dialog.Close();
    }

    [AvaloniaFact]
    public void Saving_asks_for_a_name()
    {
        Settings.Level = ControlLevel.Advanced;
        CompressDialog dialog = Show();
        Find<TextBox>(dialog, "PasswordBox").Text = Password;
        Find<TextBox>(dialog, "RepeatBox").Text = Password;
        Click(Menu(dialog)[0]);
        var naming = Assert.IsType<RenameDialog>(Assert.Single(dialog.OwnedWindows));
        Button save = Find<Button>(naming, "OkButton");
        Assert.Equal("Save", save.Content);
        Assert.False(save.IsEnabled);
        Find<TextBox>(naming, "NameBox").Text = "Mine";
        Dispatcher.UIThread.RunJobs();
        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Mine", Assert.Single(new AppSettings(SettingsPath).Presets).Name);
        Assert.DoesNotContain(Password, File.ReadAllText(SettingsPath));

        // The button says what is in use, until something is changed.
        Assert.Equal("Preset: Mine", Find<DropDownButton>(dialog, "PresetButton").Content);
        Find<ComboBox>(dialog, "StrengthBox").SelectedIndex = 0;
        Assert.Equal("Presets", Find<DropDownButton>(dialog, "PresetButton").Content);
        dialog.Close();
    }

    [AvaloniaFact]
    public void The_table_adds_changes_copies_and_removes()
    {
        Settings.Presets = [Full, new("Gone", "no.such.format")];
        Click(Menu(Show())[^1]);
        var window = new PresetsDialog(Settings, ViewModel.Extensions);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        PresetTable table = Find<PresetTable>(window, "Presets");
        DataGrid grid = table.FindControl<DataGrid>("Table")!;
        PresetRow[] Rows() => [.. ((IEnumerable<PresetRow>)grid.ItemsSource).OfType<PresetRow>()];
        bool IsOn(string name) => table.FindControl<Button>(name)!.IsEnabled;
        Assert.Equal("Full, 7z, Ultra, LZMA2, 64 MB dictionary, parts of 100 MB, 1 thread, names hidden, tested, mtm=off",
            string.Join(", ", Rows()[0].Name, Rows()[0].Format, Rows()[0].Compression, Rows()[0].Method, Rows()[0].More));
        Assert.False(IsOn("EditButton") || IsOn("DuplicateButton") || IsOn("RemoveButton"));

        // A preset of a plugin that is gone can only be removed.
        grid.SelectedItem = Rows()[1];
        Assert.Equal((false, true), (IsOn("EditButton"), IsOn("RemoveButton")));

        grid.SelectedItem = Rows()[0];
        Press(table, "DuplicateButton");
        Assert.Equal(["Full", "Full 2", "Gone"], Settings.Presets.Select(p => p.Name));
        Assert.Equal("Full 2", ((PresetRow)grid.SelectedItem!).Name);

        Press(table, "EditButton");
        var editor = Assert.IsType<CompressDialog>(Assert.Single(window.OwnedWindows));
        Assert.Equal((false, false, false), (Find<Control>(editor, "PathPanel").IsVisible, Find<Control>(editor, "PasswordField").IsVisible,
            Find<Control>(editor, "PresetButton").IsVisible));
        TextBox name = Find<TextBox>(editor, "PresetNameBox");
        Button save = Find<Button>(editor, "CreateButton");
        Assert.Equal(("Full 2", true), (name.Text, save.IsEnabled));
        name.Text = "full";
        Dispatcher.UIThread.RunJobs();
        Assert.False(save.IsEnabled);
        name.Text = "Archive";
        Dispatcher.UIThread.RunJobs();
        Find<ComboBox>(editor, "StrengthBox").SelectedIndex = 0;
        Press(editor, "CreateButton");
        Assert.Equal(["Archive", "Full", "Gone"], Settings.Presets.Select(p => p.Name));
        Assert.Equal((CompressionStrength.Store, true), (Settings.Presets[0].Strength, Settings.Presets[0].EncryptNames));
        Assert.Equal(Full, Settings.Presets[1]);

        grid.SelectAll();
        Press(table, "RemoveButton");
        Press(Assert.IsType<ConfirmDialog>(Assert.Single(window.OwnedWindows)), "ActionButton");
        Assert.Empty(Settings.Presets);
        window.Close();

        static void Press(Control owner, string button)
        {
            owner.FindControl<Button>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Simple_shows_the_button_only_if_there_is_something_to_use()
    {
        CompressDialog dialog = Show();
        Assert.False(Find<Control>(dialog, "PresetButton").IsVisible);
        dialog.Close();
        Settings.Presets = [Full];
        dialog = Show();
        Assert.True(Find<Control>(dialog, "PresetButton").IsVisible);
        dialog.Close();
    }

    [Fact]
    public void Damaged_presets_are_left_out()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """
            { "ShowHidden": true, "Presets": [ null, { "Name": "", "Format": "7z" }, { "Name": "x" }, { "Name": "y", "Format": "7z", "Strength": 99 },
              { "Name": "good", "Format": "7z" } ] }
            """);
        var settings = new AppSettings(SettingsPath);
        Assert.True(settings.ShowHidden);
        Assert.Equal("good", Assert.Single(settings.Presets).Name);
    }
}