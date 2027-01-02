using System.Reflection;
using System.Windows.Input;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Links;
using PituZip.Links.Tests;

namespace PituZip.App.Tests;

/// <summary>An archive from a link in the window: what works, what is off, and what happens without a connection.</summary>
public sealed class LinkWindowTests : AppTestBase
{
    private static readonly string[] Off =
    [
        "RevealCommand", "ChecksumCommand", "AllChecksumsCommand", "CreateChecksumFileCommand", "ConvertCommand", "EditCommentCommand", "RescueCommand",
        "AddFilesCommand", "AddFoldersCommand", "RenameCommand", "DeleteCommand", "PasteCommand",
    ];

    public LinkWindowTests()
    {
        ViewModel.LinkOptions = new LinkOptions { Patience = TimeSpan.FromSeconds(2), Pauses = [TimeSpan.FromMilliseconds(5)] };
        Directory.CreateDirectory(Path.Combine(Home, "Downloads"));
    }

    private byte[] Zip(int size = 1000) => File.ReadAllBytes(CreateZip("made.zip", [.. Enumerable.Range(0, 6).Select(i => ($"{i}.txt", Data(i, size)))]));

    private static byte[] Data(int seed, int size)
    {
        var data = new byte[size];
        new Random(seed).NextBytes(data);
        return data;
    }

    private byte[] Create(string format, CompressionSettings settings)
    {
        string source = Path.Combine(Root, "a.txt"), other = Path.Combine(Root, "b.txt"), path = Path.Combine(Root, "new." + format);
        File.WriteAllBytes(source, Data(1, 5000));
        File.WriteAllBytes(other, Data(2, 5000));
        Library.Value.Create(path, SourceScan.Run([source, other]).Items, new CreateOptions(Library.Value.Formats.Single(f => f.Name == format), settings));
        return File.ReadAllBytes(path);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 1000 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }

    /// <summary>Files in the folders for temporary copies.</summary>
    private string[] TemporaryCopies()
    {
        FieldInfo field = typeof(ViewModels.MainWindowViewModel).GetField("_temporary", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return field.GetValue(ViewModel) is not TemporaryFolder folder ? []
            : [.. Directory.GetDirectories(Path.GetDirectoryName(folder.CreateSubfolder())!).SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories))];
    }

    [Fact]
    public async Task It_opens_extracts_and_leaves_no_trace()
    {
        using var server = new TestServer(Zip());
        Dialogs.Link = server.Url("files/photos.zip?token=secret");
        await ViewModel.OpenFromLinkCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal(6, ViewModel.Items.Count);
        Assert.Equal("photos.zip – PituZip", ViewModel.Title);
        Assert.Equal(["127.0.0.1", "photos.zip"], ViewModel.Address.Select(a => a.Name));
        Assert.Contains("photos.zip", ViewModel.OpenArchiveText);
        Assert.Contains("127.0.0.1", ViewModel.Details.Rows.Select(r => r.Value));

        // The user's own folder for downloads, as a link has none.
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Ask) { TrashArchive = TrashMode.Always };
        await ViewModel.ExtractHereCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Home, "Downloads", "photos"), Dialogs.SuggestedDestination);
        Assert.Equal(6, OutputFiles().Length);
        Assert.Equal(Data(3, 1000), File.ReadAllBytes(Path.Combine(Output, "3.txt")));
        Assert.True(Dialogs.ExtractedFromLink);
        Assert.Empty(Dialogs.Trashed);

        await ViewModel.CopyPathCommand.ExecuteAsync(null);
        Assert.Equal(Dialogs.Link, Dialogs.Copied);
        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.False(ViewModel.HasArchive);
        Assert.Empty(Start.Recent);
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(Root, "settings")), f => File.ReadAllText(f) is var text && (text.Contains("secret") || text.Contains("127.0.0.1")));
    }

    [Fact]
    public async Task Every_command_works_or_is_off()
    {
        using var server = new TestServer(Zip());
        await ViewModel.OpenLinkAsync(server.Url("a.zip"));
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        Assert.All(Off, name => Assert.False(Command(name).CanExecute(null), name));
        Assert.False(ViewModel.CanEdit);
        string[] tips = [ViewModel.EditTip, ViewModel.RenameTip, ViewModel.DeleteTip, ViewModel.ConvertTip, ViewModel.ChecksumTip, ViewModel.RevealTip, ViewModel.RescueTip];
        Assert.All(tips, t => Assert.Equal("Not possible with an archive from a link", t));
        Assert.Contains(ViewModel.StatusFacts, f => f.EndsWith("to fetch"));

        // All others that can run do so without a message about a problem, and the archive can still be read.
        string[] elsewhere = [.. Off, "OpenCommand", "OpenFromLinkCommand", "CloseCommand", "GoUpCommand", "CancelCommand", "ShowStartCommand", "GoToCommand", "OpenRecentCommand"];
        foreach (PropertyInfo property in ViewModel.GetType().GetProperties().Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType) && !elsewhere.Contains(p.Name)))
        {
            var command = (ICommand)property.GetValue(ViewModel)!;
            object? parameter = property.PropertyType.GenericTypeArguments is [var type] ? type == typeof(ArchiveNode) ? ViewModel.Items[0] : null : null;
            if ((parameter is null && property.PropertyType.GenericTypeArguments.Length > 0) || !command.CanExecute(parameter))
            {
                continue;
            }

            ViewModel.SelectedItems = [ViewModel.Items[0]];
            await (command is CommunityToolkit.Mvvm.Input.IAsyncRelayCommand slow ? slow.ExecuteAsync(parameter) : Run(() => command.Execute(parameter)));
            await UntilAsync(() => ViewModel.IsIdle);
            Assert.True(Dialogs.Messages.Count == 0, $"{property.Name}: {Dialogs.Messages.FirstOrDefault()}");
            Assert.True(ViewModel.HasArchive, property.Name);
        }

        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Contains("no problems", ViewModel.Status, StringComparison.OrdinalIgnoreCase);

        // They come back with an archive on the disk.
        await ViewModel.OpenPathAsync(Path.Combine(Root, "made.zip"));
        Assert.True(ViewModel.CanEdit && ViewModel.ConvertCommand.CanExecute(null) && ViewModel.RevealCommand.CanExecute(null) && ViewModel.ChecksumCommand.CanExecute(null));
    }

    private static Task Run(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    private ICommand Command(string name) => (ICommand)ViewModel.GetType().GetProperty(name)!.GetValue(ViewModel)!;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_ranges_it_asks_and_keeps_the_copy_only_while_open(bool agrees)
    {
        using var server = new TestServer(Zip()) { HasRanges = false };
        Dialogs.Confirm = agrees;
        await ViewModel.OpenLinkAsync(server.Url("a.zip"));
        Assert.Contains("cannot be read in parts", Assert.Single(Dialogs.Confirmations));
        Assert.Equal(agrees, ViewModel.HasArchive);
        if (agrees)
        {
            Assert.All(Off, name => Assert.False(Command(name).CanExecute(null), name));
            Assert.Equal("a.zip – PituZip", ViewModel.Title);
            Assert.Single(TemporaryCopies());
            await ViewModel.CloseCommand.ExecuteAsync(null);
        }

        Assert.Empty(TemporaryCopies());
        Assert.Empty(Dialogs.Messages);
    }

    [Fact]
    public async Task Encrypted_ones_ask_for_the_password()
    {
        using var inside = new TestServer(File.ReadAllBytes(Fixture("encrypted-names.7z")));
        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(Password);
        await ViewModel.OpenLinkAsync(inside.Url("a.7z"));
        Assert.True(ViewModel.HasArchive);
        Assert.Equal([false, true], Dialogs.PasswordPrompts);
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Messages);

        // Giving up keeps the one that is open.
        Dialogs.Passwords.Enqueue(null);
        await ViewModel.OpenLinkAsync(inside.Url("other.7z"));
        Assert.Equal("a.7z – PituZip", ViewModel.Title);
    }

    [Fact]
    public async Task One_in_an_age_file_is_fetched_and_decrypted()
    {
        using var server = new TestServer(File.ReadAllBytes(Fixture("age-js.zip.age")));
        Dialogs.Passwords.Enqueue(Password);
        await ViewModel.OpenLinkAsync(server.Url("a.zip.age"));
        Assert.Single(Dialogs.Confirmations);
        Assert.Single(ViewModel.Items);
        Assert.All(Off, name => Assert.False(Command(name).CanExecute(null), name));
        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.Empty(TemporaryCopies());
    }

    [Fact]
    public async Task A_tar_gz_asks_before_all_of_it_is_fetched()
    {
        string tar = Path.Combine(Root, "x.tar"), gz = tar + ".gz";
        File.WriteAllBytes(tar, Create("tar", new CompressionSettings()));
        Library.Value.Create(gz, SourceScan.Run([tar], cancellationToken: TestContext.Current.CancellationToken).Items, new CreateOptions(Library.Value.Formats.Single(f => f.Name == "gzip"), new CompressionSettings()),
            cancellationToken: TestContext.Current.CancellationToken);
        using var server = new TestServer(File.ReadAllBytes(gz));
        await ViewModel.OpenLinkAsync(server.Url("x.tar.gz"));
        Assert.Empty(Dialogs.Confirmations);
        Assert.Equal(["a.txt", "b.txt"], ViewModel.Items.Select(i => i.Name));
        Assert.All(Off, name => Assert.False(Command(name).CanExecute(null), name));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Ask) { TrashArchive = TrashMode.Always };
        await ViewModel.ExtractHereCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(Home, "Downloads", "x"), Dialogs.SuggestedDestination);
        Assert.Empty(Dialogs.Trashed);

        ViewModel.FetchLimit = 100;
        Dialogs.Confirm = false;
        await ViewModel.OpenLinkAsync(server.Url("x.tar.gz"));
        Assert.Contains("packed together", Assert.Single(Dialogs.Confirmations));
        Assert.Single(ViewModel.Items);
    }

    [Fact]
    public async Task One_file_of_a_solid_archive_asks_once()
    {
        using var server = new TestServer(Create("7z", new CompressionSettings { Parameters = "s=on" }));
        ViewModel.FetchLimit = 100;
        await ViewModel.OpenLinkAsync(server.Url("a.7z"));
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        Dialogs.Confirm = false;
        await ViewModel.PreviewCommand.ExecuteAsync(null);
        Assert.Null(Dialogs.Preview);
        Dialogs.Confirm = true;
        await ViewModel.PreviewCommand.ExecuteAsync(null);
        await ViewModel.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(2, Dialogs.Confirmations.Count);
        Assert.NotNull(Dialogs.Preview);

        // Everything is what the user asked for anyway.
        await ViewModel.OpenLinkAsync(server.Url("a.7z"));
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Equal(2, Dialogs.Confirmations.Count);
    }

    [Fact]
    public async Task A_lost_connection_waits_for_the_user_and_goes_on()
    {
        using var server = new TestServer(Zip(1_000_000));
        await ViewModel.OpenLinkAsync(server.Url("a.zip"));
        Assert.False(ViewModel.TryAgainCommand.CanExecute(null));
        bool isDown = true;
        server.Code = (_, _) => isDown ? 503 : null;
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Ask);
        Task work = ViewModel.ExtractHereCommand.ExecuteAsync(null);
        await UntilAsync(() => ViewModel.Progress.IsLost);
        Assert.True(ViewModel.Progress.IsWindowOpen && ViewModel.TryAgainCommand.CanExecute(null) && !ViewModel.Progress.CanPause);
        Assert.Equal("Connection lost", ViewModel.Progress.StateText);
        Assert.Contains("503", ViewModel.Status);

        // Still down, so it asks again.
        int before = server.Requests;
        ViewModel.TryAgainCommand.Execute(null);
        Assert.False(ViewModel.Progress.IsLost);
        await UntilAsync(() => ViewModel.Progress.IsLost && server.Requests > before);

        isDown = false;
        ViewModel.TryAgainCommand.Execute(null);
        await work;
        Assert.False(ViewModel.Progress.IsLost);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal(6, OutputFiles().Length);
        Assert.All(Enumerable.Range(0, 6), i => Assert.Equal(Data(i, 1_000_000), File.ReadAllBytes(Path.Combine(Output, $"{i}.txt"))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancel_and_closing_the_app_end_the_waiting(bool closes)
    {
        using var server = new TestServer(Zip(1_000_000));
        await ViewModel.OpenLinkAsync(server.Url("a.zip"));
        server.Code = (_, _) => 503;
        Task work = ViewModel.TestCommand.ExecuteAsync(null);
        await UntilAsync(() => ViewModel.Progress.IsLost);
        if (closes)
        {
            ViewModel.Dispose();
        }
        else
        {
            ViewModel.CancelCommand.Execute(null);
        }

        await work.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(ViewModel.Progress.IsLost);
        Assert.Empty(Dialogs.Messages);
    }

    [Fact]
    public async Task Problems_keep_the_open_archive_and_say_why()
    {
        string path = CreateZip("here.zip", ("a.txt", [1]));
        await ViewModel.OpenPathAsync(path);
        using var page = new TestServer([1]) { ContentType = "text/html" };
        await ViewModel.OpenLinkAsync(page.Url("x.zip"));
        Assert.Contains("web page", Assert.Single(Dialogs.Messages));
        using var other = new TestServer(Data(1, 500));
        await ViewModel.OpenLinkAsync(other.Url("x.zip"));
        Assert.Equal(2, Dialogs.Messages.Count);
        Assert.Equal("here.zip – PituZip", ViewModel.Title);
        Assert.True(ViewModel.CanEdit);
    }

    [Fact]
    public async Task A_self_extracting_file_shows_its_program()
    {
        using var server = new TestServer([.. File.ReadAllBytes(SelfExtractor.ModulePath!), .. Zip()]);
        await ViewModel.OpenLinkAsync(server.Url("setup.exe"));
        await UntilAsync(() => ViewModel.ProgramName == "Same as in 7-Zip 26.06");
        Assert.True(ViewModel.IsProgramShown);
    }

    [Fact]
    public async Task The_app_can_be_started_with_a_link()
    {
        using var server = new TestServer(Zip());
        string link = server.Url("a.zip?x=1//2");
        StartRequest request = StartRequest.Parse([link]);
        Assert.Equal([link], request.Paths);
        await ViewModel.RunAsync(request);
        Assert.Equal(6, ViewModel.Items.Count);
    }

    [AvaloniaFact]
    public async Task The_dialog_works_with_the_keyboard()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new LinkDialog();
        Task<string?> result = dialog.ShowDialog<string?>(owner);
        Dispatcher.UIThread.RunJobs();
        (bool Ok, bool Problem, bool Unprotected) State() => (dialog.FindControl<Button>("OkButton")!.IsEnabled,
            dialog.FindControl<TextBlock>("Problem")!.IsVisible, dialog.FindControl<TextBlock>("Unprotected")!.IsVisible);
        foreach ((string text, bool ok, bool problem, bool unprotected) in new[]
        {
            ("htt", false, false, false), ("ftp://a/b", false, true, false), ("http://a/b.zip", true, false, true), ("", false, false, false),
        })
        {
            dialog.FindControl<TextBox>("LinkBox")!.Text = text;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((ok, problem, unprotected), State());
        }

        dialog.KeyTextInput(" https://a/b.zip ");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((true, false, false), State());
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("https://a/b.zip", await result);
        owner.Close();
    }

    [Fact]
    public void Only_the_project_for_links_can_connect()
    {
        string source = typeof(LinkWindowTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SourceFolder").Value!;
        string[] connecting = [.. Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Contains("obj"))
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("System.Net") || text.Contains("HttpClient")))
            .Select(f => Path.GetRelativePath(source, f).Split(Path.DirectorySeparatorChar)[0]).Distinct()];
        Assert.Equal(["PituZip.Links"], connecting);
    }

    [Fact]
    public void The_engine_cannot_start_a_program()
    {
        // It reads the program in front of a self-extracting archive, and must never run it.
        string source = typeof(LinkWindowTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SourceFolder").Value!;
        string[] starting = [.. Directory.EnumerateFiles(Path.Combine(source, "PituZip.Engine"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Contains("obj"))
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("Process.Start") || text.Contains("ProcessStartInfo") || text.Contains("ShellExecute") || text.Contains("CreateProcess")))
            .Select(f => Path.GetFileName(f))];
        Assert.Empty(starting);
    }
}