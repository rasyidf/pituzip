using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;

using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.App.ViewModels;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Modules.Encryption;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>Encryption around the whole archive: what the dialog offers and what is written.</summary>
public sealed class OuterEncryptionTests : AppTestBase
{
    private const string Choice = "Fake (for the whole file)";

    private readonly FakeEncryption _fake = new();
    private readonly ExtensionRegistry _extensions = ExtensionRegistry.CreateBuiltIn();

    public OuterEncryptionTests() =>
        _extensions.Add(new Module(_fake), "fake", Root, PluginCapabilities.All);

    private static T Find<T>(Window dialog, string name) where T : Control => dialog.FindControl<T>(name)!;

    private CompressDialog Show(ControlLevel level, string format)
    {
        Settings.Level = level;
        Settings.Format = format;
        var dialog = new CompressDialog(Path.Combine(Root, "photos"), "x", Settings, _extensions);
        dialog.Show();
        return dialog;
    }

    private static string[] Choices(Window dialog) => [.. Find<ComboBox>(dialog, "EncryptionBox").ItemsSource!.Cast<string>()];

    private static void Choose(Window dialog, string choice)
    {
        Find<ComboBox>(dialog, "EncryptionBox").SelectedIndex = Array.IndexOf(Choices(dialog), choice);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Type(Window dialog, string password, string? repeat = null)
    {
        Find<TextBox>(dialog, "PasswordBox").Text = password;
        Find<TextBox>(dialog, "RepeatBox").Text = repeat ?? password;
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<CompressRequest> Accept(ControlLevel level, string format, Action<Window> change)
    {
        Settings.Level = level;
        Settings.Format = format;
        var dialog = new CompressDialog(Path.Combine(Root, "photos"), "x", Settings, _extensions);
        var owner = new Window();
        owner.Show();
        Task<CompressRequest?> result = dialog.ShowDialog<CompressRequest?>(owner);
        change(dialog);
        Dispatcher.UIThread.RunJobs();
        Button create = Find<Button>(dialog, "CreateButton");
        Assert.True(create.IsEnabled);
        create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CompressRequest request = (await result)!;
        owner.Close();
        return request;
    }

    [AvaloniaTheory]
    [InlineData(ControlLevel.Simple, "7z", true, false)]
    [InlineData(ControlLevel.Simple, "zip", true, false)]
    [InlineData(ControlLevel.Simple, "tar.gz", false, false)]
    [InlineData(ControlLevel.Advanced, "7z", true, false)]
    [InlineData(ControlLevel.Advanced, "tar.gz", true, true)]
    [InlineData(ControlLevel.Professional, "7z", true, true)]
    [InlineData(ControlLevel.Professional, "tar.gz", true, true)]
    public void Controls_depend_on_level_and_format(ControlLevel level, string format, bool panel, bool field)
    {
        CompressDialog dialog = Show(level, format);
        Assert.Equal(panel, Find<Control>(dialog, "PasswordPanel").IsVisible);
        Assert.Equal(field, panel && Find<Control>(dialog, "EncryptionField").IsVisible);
        Assert.False(Find<Control>(dialog, "NameNote").IsVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public void The_format_comes_first_and_a_picked_choice_stays()
    {
        CompressDialog dialog = Show(ControlLevel.Professional, "zip");
        Assert.Equal(["AES-256 (strong)", "ZipCrypto (weak, for old programs)"], Choices(dialog).Take(2));
        Assert.Contains(Choice, Choices(dialog));
        Choose(dialog, Choice);

        ComboBox format = Find<ComboBox>(dialog, "FormatBox");
        string[] names = [.. format.ItemsSource!.Cast<string>()];
        format.SelectedIndex = Array.IndexOf(names, _extensions.Formats.Single(f => f.Id == "7z").Name);
        Dispatcher.UIThread.RunJobs();
        ComboBox encryption = Find<ComboBox>(dialog, "EncryptionBox");
        Assert.Equal(Choice, encryption.SelectedItem);
        format.SelectedIndex = Array.IndexOf(names, _extensions.Formats.Single(f => f.Id == "tar").Name);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Choice, encryption.SelectedItem);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task The_request_names_the_outer_encryption()
    {
        CompressRequest request = await Accept(ControlLevel.Professional, "7z", d =>
        {
            Type(d, Password);
            Find<CheckBox>(d, "EncryptNamesBox").IsChecked = true;
            Choose(d, Choice);
            Assert.False(Find<Control>(d, "EncryptNamesBox").IsVisible);
            Assert.Equal("The file will be named photos.7z.fake.", Find<TextBlock>(d, "NameNote").Text);
            Assert.Equal(Path.Combine(Root, "photos.7z"), Find<TextBox>(d, "PathBox").Text);
        });
        Assert.Equal(("fake.xor", null, false, Password), (request.OuterEncryption, request.Encryption, request.EncryptNames, request.Password));

        request = await Accept(ControlLevel.Professional, "7z", d => Choose(d, Choice));
        Assert.Null(request.OuterEncryption);
    }

    [AvaloniaFact]
    public async Task Simple_is_as_before()
    {
        CompressRequest request = await Accept(ControlLevel.Simple, "7z", d => Type(d, "abc"));
        Assert.Equal(new CompressRequest(Path.Combine(Root, "photos.7z"), "7z", CompressionStrength.Normal, "abc", false), request);
    }

    [AvaloniaFact]
    public void Problems_are_explained()
    {
        CompressDialog dialog = Show(ControlLevel.Advanced, "tar");
        Button create = Find<Button>(dialog, "CreateButton");
        TextBlock problem = Find<TextBlock>(dialog, "Problem");
        Type(dialog, "abc");
        Choose(dialog, Choice);
        Assert.Equal("Use at least 4 characters.", problem.Text);
        Type(dialog, Password, "other");
        Assert.Equal("The passwords do not match.", problem.Text);
        Type(dialog, Password);
        Assert.True(create.IsEnabled);
        dialog.Close();

        dialog = Show(ControlLevel.Professional, "7z");
        Type(dialog, Password);
        Choose(dialog, Choice);
        Find<TextBox>(dialog, "VolumeBox").Text = "2 MB";
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find<Button>(dialog, "CreateButton").IsEnabled);
        Assert.Equal("An archive with this encryption cannot be split into parts.", Find<TextBlock>(dialog, "Problem").Text);
        dialog.Close();

        Directory.CreateDirectory(Path.Combine(Root, "photos.tar.fake"));
        dialog = Show(ControlLevel.Advanced, "tar");
        Type(dialog, Password);
        Choose(dialog, Choice);
        Assert.Equal("A folder with this name already exists.", Find<TextBlock>(dialog, "Problem").Text);
        dialog.Close();
    }

    private MainWindowViewModel CreateViewModel() =>
        new(Dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()), CreateStartPage(), Settings, _extensions);

    private string Source()
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "photos")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), "hello");
        return folder;
    }

    private CompressRequest Request(string name, string format) =>
        new(Path.Combine(Output, name), format, CompressionStrength.Normal, Password, false) { OuterEncryption = _fake.Id };

    private async Task Compress(CompressRequest request, string source)
    {
        using MainWindowViewModel viewModel = CreateViewModel();
        Dialogs.PathsToPick = [source];
        Dialogs.Compress = request;
        await viewModel.NewFromFoldersCommand.ExecuteAsync(null);
    }

    private string[] OutputEntries() => Directory.Exists(Output)
        ? [.. Directory.EnumerateFileSystemEntries(Output).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal)]
        : [];

    [AvaloniaFact]
    public async Task Tar_gz_is_encrypted_and_keeps_the_name_of_its_tar()
    {
        await Compress(Request("photos.tar.gz", "tar.gz"), Source());
        Assert.Equal(["photos.tar.gz.fake"], OutputEntries());

        string plain = Path.Combine(Root, "plain.tar.gz");
        EncryptedFile.Decrypt(_fake, Path.Combine(Output, "photos.tar.gz.fake"), plain, Password, null, CancellationToken.None);
        SevenZipLibrary library = SevenZipLibrary.Load();
        string inner = Directory.CreateDirectory(Path.Combine(Root, "inner")).FullName;
        using (SevenZipArchive gzip = library.Open(plain))
        {
            Assert.Equal("photos.tar", Assert.Single(gzip.Entries).Path);
            gzip.Extract(inner);
        }

        using SevenZipArchive tar = library.Open(Path.Combine(inner, "photos.tar"));
        Assert.Contains(tar.Entries, e => e.Path.Replace('\\', '/') == "photos/a.txt");
    }

    [AvaloniaFact]
    public async Task Own_temporaries_never_get_into_the_archive()
    {
        string source = Source();
        CompressRequest request = Request("x.7z", "7z") with { Path = Path.Combine(source, "x.7z") };
        await Compress(request, source);

        string plain = Path.Combine(Root, "plain.7z");
        EncryptedFile.Decrypt(_fake, Path.Combine(source, "x.7z.fake"), plain, Password, null, CancellationToken.None);
        using SevenZipArchive archive = SevenZipLibrary.Load().Open(plain);
        Assert.False(archive.IsEncrypted);
        Assert.Equal(["photos", "photos/a.txt"], archive.Entries.Select(e => e.Path.Replace('\\', '/')).Order(StringComparer.Ordinal));
        Assert.Equal(["a.txt", "x.7z.fake"], Directory.EnumerateFileSystemEntries(source).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_failed_encryption_leaves_nothing_behind()
    {
        _fake.BeforeEncrypt = () => throw new InvalidOperationException("broken");
        await Compress(Request("photos.7z", "7z"), Source());
        Assert.Contains("Fake: broken", Assert.Single(Dialogs.Messages));
        Assert.Empty(OutputEntries());
    }

    [AvaloniaFact]
    public async Task A_cancelled_encryption_leaves_nothing_behind()
    {
        _fake.BeforeEncrypt = () => throw new OperationCanceledException();
        await Compress(Request("photos.7z", "7z"), Source());
        Assert.Empty(Dialogs.Messages);
        Assert.Empty(OutputEntries());
    }

    [AvaloniaFact]
    public async Task An_existing_file_is_replaced_only_if_the_user_agrees()
    {
        Directory.CreateDirectory(Output);
        string target = Path.Combine(Output, "photos.7z.fake");
        File.WriteAllText(target, "old");

        Dialogs.Confirm = false;
        await Compress(Request("photos.7z", "7z"), Source());
        Assert.Equal("photos.7z.fake already exists. Replace it?", Assert.Single(Dialogs.Confirmations));
        Assert.Equal("old", File.ReadAllText(target));

        Dialogs.Confirm = true;
        await Compress(Request("photos.7z", "7z"), Source());
        Assert.NotEqual("old", File.ReadAllText(target));
        Assert.Equal(["photos.7z.fake"], OutputEntries());
    }

    [AvaloniaFact]
    public async Task Splitting_and_unknown_encryptions_are_refused()
    {
        await Compress(Request("photos.7z", "7z") with { VolumeBytes = 1 << 20 }, Source());
        await Compress(Request("photos.7z", "7z") with { OuterEncryption = "no.such" }, Source());
        Assert.Equal(["An archive with this encryption cannot be split into parts.", "The encryption no.such is not available."],
            Dialogs.Messages);
        Assert.Empty(OutputEntries());
    }

    private sealed class Module(IArchiveEncryption encryption) : IPituZipPlugin
    {
        public void Initialize(IPluginContext context) => context.AddEncryption(encryption);
    }
}