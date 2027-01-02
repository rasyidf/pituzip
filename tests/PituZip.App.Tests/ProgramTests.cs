using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

using PituZip.App.Views;
using PituZip.CommandLine;
using PituZip.Engine;

namespace PituZip.App.Tests;

/// <summary>Self-extracting files in the window and on the command line.</summary>
public sealed class ProgramTests : AppTestBase
{
    private const string Setup = ";!@Install@!UTF-8!\nRunProgram=\"setup.exe\"\n;!@InstallEnd@!";

    private string CreateProgram(string between = "", Func<byte[], byte[]>? change = null)
    {
        byte[] zip = File.ReadAllBytes(CreateZip("a.zip", ("a.txt", "hello"u8.ToArray()), ("b.txt", "world"u8.ToArray())));
        string path = Path.Combine(Root, "setup.exe");
        File.WriteAllBytes(path, [.. File.ReadAllBytes(SelfExtractor.ModulePath!), .. System.Text.Encoding.UTF8.GetBytes(between), .. change?.Invoke(zip) ?? zip]);
        return path;
    }

    private async Task OpenAsync(string path)
    {
        await ViewModel.OpenPathAsync(path);
        for (int i = 0; i < 200 && ViewModel.ProgramName.EndsWith('…'); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static (int Code, string Output, string Error) Run(params string[] arguments)
    {
        StringWriter output = new(), error = new();
        int code = new CommandLineApp(output, error, new PasswordSource(error, null), false).Run(arguments, TestContext.Current.CancellationToken);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task The_window_says_what_is_known()
    {
        await OpenAsync(CreateProgram());
        Assert.True(ViewModel.IsProgramShown);
        Assert.Equal(["a.txt", "b.txt"], ViewModel.Items.Select(i => i.Name));
        Assert.Equal(("Same as in 7-Zip 26.06", "Not signed", null, "Not tested"),
            (ViewModel.ProgramName, ViewModel.ProgramPublisher, ViewModel.ProgramBetween, ViewModel.ProgramArchive));
        Assert.False(ViewModel.CanEdit);

        // Only a test of everything counts.
        ViewModel.SelectedItems = [ViewModel.Items[0]];
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Equal("Not tested", ViewModel.ProgramArchive);
        await ViewModel.TestProgramCommand.ExecuteAsync(null);
        Assert.Equal(("Passed the test", false), (ViewModel.ProgramArchive, ViewModel.HasFailedTest));

        // It is gone with the archive, and another one does not inherit anything.
        await ViewModel.OpenPathAsync(Path.Combine(Root, "a.zip"));
        Assert.False(ViewModel.IsProgramShown);
        await OpenAsync(Path.Combine(Root, "setup.exe"));
        Assert.Equal("Not tested", ViewModel.ProgramArchive);
    }

    [Fact]
    public async Task A_damaged_archive_shows_as_a_problem()
    {
        await OpenAsync(CreateProgram(change: b =>
        {
            b[b.AsSpan().IndexOf("hello"u8)] ^= 1;
            return b;
        }));
        await ViewModel.TestProgramCommand.ExecuteAsync(null);
        Assert.Equal(("1 problem", true), (ViewModel.ProgramArchive, ViewModel.HasFailedTest));
    }

    [Fact]
    public async Task Instructions_can_be_read()
    {
        await OpenAsync(CreateProgram(Setup));
        Assert.True(ViewModel.HasInstructions);
        await ViewModel.ShowInstructionsCommand.ExecuteAsync(null);
        Assert.Contains("RunProgram=\"setup.exe\"", Dialogs.LastDetails);
    }

    [AvaloniaFact]
    public async Task The_bar_is_only_there_for_such_files()
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await OpenAsync(CreateProgram());
        Border bar = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ProgramBar");
        Assert.True(bar.IsEffectivelyVisible);
        Assert.Equal("Same as in 7-Zip 26.06", window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ProgramNameText").Text);
        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.False(bar.IsEffectivelyVisible);
        window.Close();
    }

    [Fact]
    public void The_command_line_prints_the_same()
    {
        (int code, string output, string error) = Run("inspect", CreateProgram(Setup));
        Assert.Equal((0, ""), (code, error));
        Assert.Contains("Same as in 7-Zip 26.06", output);
        Assert.Contains("RunProgram=\"setup.exe\"", output);
        Assert.Contains("Not signed", output);
        Assert.Contains("zip, not tested", output);
        Assert.DoesNotContain("safe", output);

        Assert.Equal(CommandLineApp.Failed, Run("inspect", Path.Combine(Root, "a.zip")).Code);
    }
}