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
    public void Saving_asks_for_a_name_and_removing_takes_it_off_the_list()
    {
        Settings.Level = ControlLevel.Advanced;
        CompressDialog dialog = Show();
        Find<TextBox>(dialog, "PasswordBox").Text = Password;
        Find<TextBox>(dialog, "RepeatBox").Text = Password;
        Click(Assert.Single(Menu(dialog)));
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

        MenuItem remove = Menu(dialog)[^1];
        Click((MenuItem)remove.Items[0]!);
        Assert.Empty(new AppSettings(SettingsPath).Presets);
        dialog.Close();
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