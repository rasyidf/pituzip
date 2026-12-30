using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;

using SevenZip.App.Services;
using SevenZip.App.Views;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Tests;

/// <summary>The create and extract dialogs with few and many controls.</summary>
public sealed class LevelTests : AppTestBase
{
    private static T Find<T>(Window dialog, string name) where T : Control => dialog.FindControl<T>(name)!;

    private static async Task<T?> Accept<T>(Window dialog, string button, Action change) where T : class
    {
        var owner = new Window();
        owner.Show();
        Task<T?> result = dialog.ShowDialog<T?>(owner);
        change();
        Dispatcher.UIThread.RunJobs();
        Button accept = Find<Button>(dialog, button);
        Assert.True(accept.IsEnabled);
        accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        T? value = await result;
        owner.Close();
        return value;
    }

    private static string[] Formats(Window dialog) => [.. Find<ComboBox>(dialog, "FormatBox").ItemsSource!.Cast<string>()];

    [AvaloniaTheory]
    [InlineData(ControlLevel.Simple, new string[0])]
    [InlineData(ControlLevel.Advanced, new[] { "MethodField", "DictionaryField", "ThreadsField", "VolumeField", "SolidBox", "SortBox" })]
    [InlineData(ControlLevel.Professional, new[]
    {
        "MethodField", "DictionaryField", "ThreadsField", "VolumeField", "SolidBox", "SortBox", "WordField", "BlockField", "ParametersField", "MemoryText",
    })]
    public void Each_level_shows_its_controls(ControlLevel level, string[] visible)
    {
        Settings.Level = level;
        var dialog = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
        dialog.Show();
        string[] all = ["MethodField", "DictionaryField", "ThreadsField", "VolumeField", "SolidBox", "SortBox", "WordField", "BlockField", "ParametersField", "MemoryText"];
        Assert.Equal(visible, all.Where(n => Find<Control>(dialog, n).IsVisible));
        Assert.True(Find<Control>(dialog, "PasswordPanel").IsVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public void Sorting_needs_files_that_are_compressed_together()
    {
        Settings.Level = ControlLevel.Advanced;
        var dialog = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
        dialog.Show();
        CheckBox sort = Find<CheckBox>(dialog, "SortBox");
        Assert.False(dialog.CreatePreset("x").SortByType);
        sort.IsChecked = true;
        Assert.True(dialog.CreatePreset("x").SortByType);

        Find<CheckBox>(dialog, "SolidBox").IsChecked = false;
        Assert.False(sort.IsEnabled);
        Assert.False(dialog.CreatePreset("x").SortByType);

        Find<CheckBox>(dialog, "SolidBox").IsChecked = true;
        Find<ComboBox>(dialog, "FormatBox").SelectedIndex = 1;
        Assert.False(sort.IsVisible);
        Assert.False(dialog.CreatePreset("x").SortByType);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Professional_choices_reach_the_request_and_simple_ignores_them()
    {
        Settings.Level = ControlLevel.Professional;
        string path = Path.Combine(Root, "x");
        var dialog = new CompressDialog(path, "x", Settings);
        void Choose()
        {
            Find<ComboBox>(dialog, "MethodBox").SelectedIndex = 1;
            Find<ComboBox>(dialog, "DictionaryBox").SelectedIndex = 1;
            Find<ComboBox>(dialog, "WordBox").SelectedIndex = 1;
            Find<ComboBox>(dialog, "BlockBox").SelectedIndex = 2;
            Find<ComboBox>(dialog, "ThreadsBox").SelectedIndex = 1;
            Find<CheckBox>(dialog, "SortBox").IsChecked = true;
            Find<TextBox>(dialog, "VolumeBox").Text = "2 MB";
            Find<TextBox>(dialog, "ParametersBox").Text = " mc=100 ";
        }

        CompressRequest request = (await Accept<CompressRequest>(dialog, "CreateButton", Choose))!;
        Assert.Equal((1, 4, 1, 2L << 20, "mc=100"),
            (request.DictionaryMegabytes, request.SolidBlockMegabytes, request.Threads, request.VolumeBytes, request.Parameters));
        Assert.NotEqual(CompressionMethod.Automatic, request.Method);
        Assert.NotNull(request.WordSize);
        Assert.True(request.SortByType);

        dialog = new CompressDialog(path, "x", Settings);
        request = (await Accept<CompressRequest>(dialog, "CreateButton", () =>
        {
            Choose();
            Find<LevelPicker>(dialog, "LevelBox").Level = ControlLevel.Simple;
        }))!;
        Assert.Equal(new CompressRequest(path + ".7z", "7z", CompressionStrength.Normal, null, false), request);
        Assert.Equal(ControlLevel.Simple, new AppSettings(SettingsPath).Level);
    }

    [AvaloniaFact]
    public void Formats_depend_on_the_level_and_the_number_of_files()
    {
        string file = WriteTextFile("notes.txt");
        var dialog = new CompressDialog(Path.Combine(Root, "notes"), "x", Settings, null, file);
        dialog.Show();
        Assert.Equal(4, Formats(dialog).Length);
        Find<LevelPicker>(dialog, "LevelBox").Level = ControlLevel.Professional;
        Assert.Equal(ViewModel.Extensions.Formats.Select(f => f.Name), Formats(dialog));

        ComboBox format = Find<ComboBox>(dialog, "FormatBox");
        TextBox path = Find<TextBox>(dialog, "PathBox");
        string[] ids = [.. ViewModel.Extensions.Formats.Select(f => f.Id)];
        format.SelectedIndex = Array.IndexOf(ids, "gz");
        Assert.Equal(file + ".gz", path.Text);
        Assert.False(Find<Control>(dialog, "EncryptNamesBox").IsVisible);
        format.SelectedIndex = Array.IndexOf(ids, "tar.gz");
        Assert.Equal(Path.Combine(Root, "notes.tar.gz"), path.Text);

        // The chosen format stays when the level no longer offers it.
        format.SelectedIndex = Array.IndexOf(ids, "wim");
        Find<LevelPicker>(dialog, "LevelBox").Level = ControlLevel.Simple;
        Assert.Equal(5, Formats(dialog).Length);
        Assert.EndsWith(".wim", path.Text);
        dialog.Close();

        dialog = new CompressDialog(Path.Combine(Root, "x"), "2 items", Settings);
        dialog.Show();
        Find<LevelPicker>(dialog, "LevelBox").Level = ControlLevel.Professional;
        Assert.Equal(ViewModel.Extensions.Formats.Count(f => !f.HoldsOneFile), Formats(dialog).Length);
        dialog.Close();
    }

    [AvaloniaFact]
    public void Wrong_input_is_explained()
    {
        Settings.Level = ControlLevel.Professional;
        var dialog = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
        dialog.Show();
        Button create = Find<Button>(dialog, "CreateButton");
        TextBox volume = Find<TextBox>(dialog, "VolumeBox");
        TextBox parameters = Find<TextBox>(dialog, "ParametersBox");
        volume.Text = "many";
        Dispatcher.UIThread.RunJobs();
        Assert.False(create.IsEnabled);
        volume.Text = "";
        parameters.Text = "=";
        Dispatcher.UIThread.RunJobs();
        Assert.False(create.IsEnabled);
        Assert.True(Find<Control>(dialog, "Problem").IsVisible);

        // What is hidden cannot stop the user.
        Find<LevelPicker>(dialog, "LevelBox").Level = ControlLevel.Simple;
        Dispatcher.UIThread.RunJobs();
        Assert.True(create.IsEnabled);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Extract_dialog_returns_what_its_level_shows()
    {
        Settings.Level = ControlLevel.Professional;
        var dialog = new ExtractDialog(Output, "x", Settings, needsPassword: true);
        void Choose()
        {
            Find<ComboBox>(dialog, "OverwriteBox").SelectedIndex = 4;
            Find<ComboBox>(dialog, "PathsBox").SelectedIndex = 1;
            Find<CheckBox>(dialog, "DuplicateRootBox").IsChecked = true;
            Find<TextBox>(dialog, "PasswordBox").Text = Password;
            Find<TextBox>(dialog, "IncludeBox").Text = "*.txt";
            Find<TextBox>(dialog, "ExcludeBox").Text = "b*";
        }

        ExtractRequest? request = await Accept<ExtractRequest>(dialog, "ExtractButton", Choose);
        Assert.Equal(new ExtractRequest(Output, OverwriteMode.Ask)
        {
            Paths = PathMode.Relative,
            Password = Password,
            Include = "*.txt",
            Exclude = "b*",
        }, request);
        Assert.Equal(PathMode.Relative, new AppSettings(SettingsPath).ExtractPaths);

        dialog = new ExtractDialog(Output, "x", Settings, needsPassword: true);
        request = await Accept<ExtractRequest>(dialog, "ExtractButton", () =>
        {
            Choose();
            Find<ComboBox>(dialog, "OverwriteBox").SelectedIndex = 2;
            Find<LevelPicker>(dialog, "LevelBox").Level = ControlLevel.Simple;
        });
        Assert.Equal(new ExtractRequest(Output, OverwriteMode.Rename), request);
    }

    [AvaloniaFact]
    public async Task Overwrite_dialog_compares_both_files()
    {
        string path = CreateZip("a.zip", ("a.txt", new byte[3]));
        using var archive = SevenZipLibrary.Load().Open(path);
        var dialog = new OverwriteDialog(new OverwriteQuestion(WriteTextFile("a.txt"), archive.Entries[0]));
        OverwriteAnswer? answer = await Accept<OverwriteAnswer>(dialog, "RenameButton", () =>
        {
            Assert.Contains("3 bytes", Find<TextBlock>(dialog, "NewText").Text);
            Assert.Contains("4 bytes", Find<TextBlock>(dialog, "ExistingText").Text);
            Find<CheckBox>(dialog, "ForAllBox").IsChecked = true;
        });
        Assert.Equal(new OverwriteAnswer(OverwriteMode.Rename, true), answer);
    }

    private string WriteTextFile(string name)
    {
        string path = Path.Combine(Root, name);
        File.WriteAllText(path, "text");
        return path;
    }
}