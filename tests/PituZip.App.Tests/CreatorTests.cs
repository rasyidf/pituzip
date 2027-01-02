using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>Tabs, dates, existing archives, comments, self-extracting files and the trash, in the create dialog and behind it.</summary>
public sealed class CreatorTests : AppTestBase
{
    private static T Find<T>(Window dialog, string name) where T : Control => dialog.FindControl<T>(name)!;

    private CompressDialog Show(ControlLevel level = ControlLevel.Advanced)
    {
        Settings.Level = level;
        var dialog = new CompressDialog(Path.Combine(Root, "x"), "x", Settings);
        dialog.Show();
        return dialog;
    }

    private static CompressRequest RequestOf(CompressDialog dialog)
    {
        Dispatcher.UIThread.RunJobs();
        return dialog.CreateRequest();
    }

    private string WriteFile(string name, string text, int hours = 0)
    {
        string path = Path.Combine(Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(hours));
        return path;
    }

    private async Task Create(string source, CompressRequest request)
    {
        Dialogs.PathsToPick = [source];
        Dialogs.Compress = request;
        await ViewModel.NewFromFilesCommand.ExecuteAsync(null);
    }

    private CompressRequest Request(string name, string format, string? password = null) =>
        new(Path.Combine(Root, name), format, CompressionStrength.Normal, password, false);

    [AvaloniaFact]
    public void Simple_has_one_page_and_the_others_have_tabs()
    {
        CompressDialog dialog = Show(ControlLevel.Simple);
        string[] pages = ["GeneralPage", "ProtectionPage", "OptionsPage", "CommentPage"];
        string[] Visible() => [.. pages.Where(p => Find<Control>(dialog, p).IsVisible)];
        Assert.False(Find<Control>(dialog, "Tabs").IsVisible || Find<Control>(dialog, "NameFields").IsVisible);
        Assert.Equal(["GeneralPage", "ProtectionPage"], Visible());

        Find<LevelSwitch>(dialog, "LevelBox").Level = ControlLevel.Advanced;
        Assert.True(Find<Control>(dialog, "Tabs").IsVisible);
        Assert.Equal(["GeneralPage"], Visible());
        foreach ((string tab, string page) in new[] { ("OptionsTab", "OptionsPage"), ("CommentTab", "CommentPage"), ("ProtectionTab", "ProtectionPage") })
        {
            Find<RadioButton>(dialog, tab).IsChecked = true;
            Assert.Equal([page], Visible());
        }

        dialog.Close();
    }

    [AvaloniaFact]
    public void The_name_follows_the_date_and_the_kind_of_file_but_keeps_what_was_typed()
    {
        CompressDialog dialog = Show();
        TextBox path = Find<TextBox>(dialog, "PathBox");
        ComboBox stamp = Find<ComboBox>(dialog, "StampBox"), format = Find<ComboBox>(dialog, "FormatBox");
        string Name()
        {
            Dispatcher.UIThread.RunJobs();
            return Path.GetFileName(path.Text!);
        }

        stamp.SelectedIndex = 1;
        Assert.Matches(@"^x \d{4}-\d\d-\d\d\.7z$", Name());
        stamp.SelectedIndex = 2;
        Assert.Matches(@"^x \d{4}-\d\d-\d\d \d\d\.\d\d\.7z$", Name());
        Find<CheckBox>(dialog, "SelfExtractingBox").IsChecked = true;
        Assert.Matches(@"^x \d{4}-\d\d-\d\d \d\d\.\d\d\.exe$", Name());
        Find<CheckBox>(dialog, "SelfExtractingBox").IsChecked = false;
        stamp.SelectedIndex = 0;
        Assert.Equal("x.7z", Name());

        path.Text = Path.Combine(Root, "report.v2.7z");
        stamp.SelectedIndex = 1;
        Assert.Matches(@"^report\.v2 \d{4}-\d\d-\d\d\.7z$", Name());
        path.Text = Path.Combine(Root, "report.v2.7z");
        format.SelectedIndex = 1;
        stamp.SelectedIndex = 0;
        Assert.Equal("report.v2.zip", Name());
        dialog.Close();
    }

    [AvaloniaFact]
    public void A_name_that_has_the_ending_already_does_not_get_it_twice()
    {
        CompressDialog dialog = Show();
        TextBox path = Find<TextBox>(dialog, "PathBox");
        ComboBox format = Find<ComboBox>(dialog, "FormatBox");
        format.SelectedIndex = 1;
        path.Text = Path.Combine(Root, "Studio Assets.7z");
        format.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Studio Assets.7z", Path.GetFileName(path.Text));

        // Another level keeps what was typed and chosen.
        Find<TextBox>(dialog, "PasswordBox").Text = "pä";
        foreach (ControlLevel level in new[] { ControlLevel.Simple, ControlLevel.Professional, ControlLevel.Advanced })
        {
            Find<LevelSwitch>(dialog, "LevelBox").Level = level;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(("Studio Assets.7z", 0, "pä"), (Path.GetFileName(path.Text), format.SelectedIndex, Find<TextBox>(dialog, "PasswordBox").Text));
        }

        dialog.Close();
    }

    [AvaloniaFact]
    public void Choices_that_do_not_go_together_are_off()
    {
        CompressDialog dialog = Show();
        ComboBox existing = Find<ComboBox>(dialog, "ExistingBox");
        CheckBox trash = Find<CheckBox>(dialog, "TrashBox"), program = Find<CheckBox>(dialog, "SelfExtractingBox");
        Find<TextBox>(dialog, "VolumeBox").Text = "1 MB";
        Assert.NotNull(RequestOf(dialog).VolumeBytes);
        trash.IsChecked = true;
        CompressRequest request = RequestOf(dialog);
        Assert.True(request is { DeleteOriginals: true, TestAfterCreate: true });

        existing.SelectedIndex = 2;
        request = RequestOf(dialog);
        Assert.Equal((ExistingArchive.AddNewer, null, false), (request.Existing, request.VolumeBytes, request.DeleteOriginals));

        program.IsChecked = true;
        request = RequestOf(dialog);
        Assert.Equal((ExistingArchive.Replace, null, true), (request.Existing, request.VolumeBytes, request.SelfExtracting));

        // zip has a comment, but no program.
        Find<TextBox>(dialog, "CommentBox").Text = "hello";
        Assert.Null(RequestOf(dialog).Comment);
        Find<ComboBox>(dialog, "FormatBox").SelectedIndex = 1;
        request = RequestOf(dialog);
        Assert.Equal(("hello", false), (request.Comment, request.SelfExtracting));

        // What the simplest level hides does not count. The trash is at every level.
        Find<LevelSwitch>(dialog, "LevelBox").Level = ControlLevel.Simple;
        request = RequestOf(dialog);
        Assert.Equal((ExistingArchive.Replace, true, null), (request.Existing, request.DeleteOriginals, request.Comment));
        dialog.Close();
    }

    [AvaloniaFact]
    public void A_preset_keeps_the_new_choices_but_never_the_trash()
    {
        CompressDialog dialog = Show();
        Find<ComboBox>(dialog, "StampBox").SelectedIndex = 1;
        Find<ComboBox>(dialog, "ExistingBox").SelectedIndex = 1;
        Find<CheckBox>(dialog, "TrashBox").IsChecked = true;
        CompressPreset preset = dialog.CreatePreset("Daily");
        Assert.Equal((NameStamp.Date, ExistingArchive.AddAndReplace, false), (preset.Stamp, preset.Existing, preset.TestAfterCreate));
        Settings.StorePresets([preset]);
        dialog.Close();

        Assert.Equal(preset, Assert.Single(new AppSettings(SettingsPath).Presets));
        dialog = Show(ControlLevel.Simple);
        dialog.Apply(preset);
        Assert.Matches(@"x \d{4}-\d\d-\d\d\.7z$", Find<TextBox>(dialog, "PathBox").Text);
        Assert.Equal(preset, dialog.CreatePreset("Daily"));
        Assert.False(RequestOf(dialog).DeleteOriginals);
        dialog.Close();
    }

    [AvaloniaFact]
    public void Converting_offers_a_free_name_or_that_of_the_old_archive()
    {
        string old = CreateZip("a.zip", ("a.txt", [1]));
        Settings.Level = ControlLevel.Advanced;
        Settings.Format = "zip";
        Settings.SkipSystemFiles = true;
        CompressDialog dialog = CompressDialog.ForConversion([old], Path.Combine(Root, "a"), Settings, ViewModel.Extensions);
        dialog.Show();
        TextBox path = Find<TextBox>(dialog, "PathBox");
        Button convert = Find<Button>(dialog, "CreateButton");
        Assert.Equal("a (2).zip", Path.GetFileName(path.Text));
        Assert.False(RequestOf(dialog).SkipSystemFiles);
        Assert.False(Find<Control>(dialog, "NameFields").IsVisible || Find<Control>(dialog, "CommentTab").IsVisible);
        Find<CheckBox>(dialog, "TrashBox").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((old, true), (path.Text, convert.IsEnabled));
        Find<CheckBox>(dialog, "TrashBox").IsChecked = false;
        path.Text = old;
        Dispatcher.UIThread.RunJobs();
        Assert.False(convert.IsEnabled);
        dialog.Close();

        dialog = CompressDialog.ForConversion([old, old], Path.Combine(Root, "a"), Settings, ViewModel.Extensions);
        dialog.Show();
        Assert.Equal((false, true), (Find<Control>(dialog, "PathPanel").IsVisible, Find<Button>(dialog, "CreateButton").IsEnabled));
        dialog.Close();
    }

    [Theory]
    [InlineData(ExistingArchive.AddAndReplace, "old two", null)]
    [InlineData(ExistingArchive.AddNewer, "old one", null)]
    [InlineData(ExistingArchive.AddAndReplace, "old two", Password)]
    public async Task Adds_to_an_existing_archive(ExistingArchive mode, string expected, string? password)
    {
        string old = WriteFile("in/old.txt", "old one");
        string kept = WriteFile("kept.txt", "kept");
        await Create(kept, Request("a.7z", "7z", password));
        await Create(old, Request("a.7z", "7z", password) with { Existing = ExistingArchive.AddAndReplace });
        WriteFile("in/old.txt", "old two", hours: -5);
        await Create(old, Request("a.7z", "7z", password) with { Existing = mode });

        Assert.Empty(Dialogs.Messages);
        Assert.Empty(Dialogs.Confirmations);
        using SevenZipArchive archive = SevenZipLibrary.Load().Open(Path.Combine(Root, "a.7z"), password, TestContext.Current.CancellationToken);
        Assert.Equal(["kept.txt", "old.txt"], archive.Entries.Select(e => e.Path).Order());
        Assert.Equal(password is not null, archive.Entries.All(e => e.IsEncrypted));
        archive.Extract(Output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, File.ReadAllText(Path.Combine(Output, "old.txt")));
    }

    [Fact]
    public async Task A_password_does_not_go_with_an_open_archive()
    {
        string file = WriteFile("a.txt", "a");
        await Create(file, Request("a.zip", "zip"));
        byte[] before = File.ReadAllBytes(Path.Combine(Root, "a.zip"));
        await Create(file, Request("a.zip", "zip", Password) with { Existing = ExistingArchive.AddAndReplace, DeleteOriginals = true });
        Assert.Contains("has no password", Assert.Single(Dialogs.Messages));
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(Root, "a.zip")));
        Assert.Empty(Dialogs.Trashed);
    }

    [Theory]
    [InlineData("x.7z", "7z", null, null)]
    [InlineData("x.tar.gz", "tar.gz", null, null)]
    [InlineData("x.zip", "zip", Password, null)]
    [InlineData("x.7z", "7z", Password, "age")]
    public async Task Originals_go_to_the_trash_after_a_test(string name, string format, string? password, string? outer)
    {
        WriteFile("in/a.txt", "a");
        string folder = Path.Combine(Root, "in");
        await Create(folder, Request(name, format, password) with { DeleteOriginals = true, OuterEncryption = outer });
        Assert.Empty(Dialogs.Messages);
        Assert.Equal([folder], Dialogs.Trashed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Originals_stay_if_something_is_missing_or_the_archive_is_among_them(bool inside)
    {
        WriteFile("in/a.txt", "a");
        string folder = Path.Combine(Root, "in");
        if (!inside)
        {
            File.CreateSymbolicLink(Path.Combine(folder, "link"), "a.txt");
        }

        // wim has no links.
        await Create(folder, (inside ? Request("in/x.7z", "7z") : Request("x.wim", "wim")) with { DeleteOriginals = true });
        Assert.Empty(Dialogs.Trashed);
        Assert.NotEmpty(Dialogs.Messages);
        Assert.True(File.Exists(Path.Combine(folder, "a.txt")));
    }

    [Fact]
    public async Task The_comment_of_an_archive_can_be_changed()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("dir/a.txt", [1])));
        Assert.True(ViewModel.EditCommentCommand.CanExecute(null));
        Dialogs.Comment = "Hello";
        await ViewModel.EditCommentCommand.ExecuteAsync(null);
        Assert.Equal(("", "Hello"), (Dialogs.OldComment, ViewModel.Details.Comment));
        Dialogs.Comment = " ";
        await ViewModel.EditCommentCommand.ExecuteAsync(null);
        Assert.Equal(("Hello", false), (Dialogs.OldComment, ViewModel.Details.HasComment));

        await Create(WriteFile("b.txt", "b"), Request("b.7z", "7z"));
        Assert.False(ViewModel.EditCommentCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void The_comment_dialog_checks_the_length()
    {
        var dialog = new CommentDialog("old");
        dialog.Show();
        TextBox box = Find<TextBox>(dialog, "CommentBox");
        Button save = Find<Button>(dialog, "SaveButton");
        Assert.Equal(("old", false), (box.Text, save.IsEnabled));
        box.Text = string.Empty;
        Dispatcher.UIThread.RunJobs();
        Assert.True(save.IsEnabled);
        box.Text = new string('x', 70_000);
        Dispatcher.UIThread.RunJobs();
        Assert.False(save.IsEnabled);
        dialog.Close();
    }
}