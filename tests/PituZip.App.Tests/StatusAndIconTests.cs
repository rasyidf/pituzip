using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Models;
using PituZip.App.ViewModels;
using PituZip.App.Views;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Tests;

/// <summary>The status bar, the icons of files, and the buttons for more or fewer choices.</summary>
public sealed class StatusAndIconTests : AppTestBase
{
    [Theory]
    [InlineData("a.JPG", FileKind.Image)]
    [InlineData("a.mp3", FileKind.Audio)]
    [InlineData("a.mp4", FileKind.Video)]
    [InlineData("a.pdf", FileKind.Document)]
    [InlineData("a.cs", FileKind.Code)]
    [InlineData("a.ttf", FileKind.Font)]
    [InlineData("a.exe", FileKind.Program)]
    [InlineData("a.tar.gz", FileKind.Archive)]
    [InlineData("README", FileKind.Other)]
    public void Kind_follows_the_extension(string name, FileKind kind) => Assert.Equal(kind, FileKinds.Of(name));

    [Fact]
    public async Task Status_bar_describes_the_archive_in_the_explorer_only()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", [1]), ("b.txt", [2])));
        Assert.True(ViewModel.IsStatusVisible);
        Assert.Equal("zip", ViewModel.StatusFacts[0]);
        ViewModel.ShowStartCommand.Execute(null);
        await ViewModel.CloseCommand.ExecuteAsync(null);
        Assert.False(ViewModel.IsStatusVisible);
    }

    [Fact]
    public async Task The_status_bar_can_be_hidden_but_comes_back_for_long_work()
    {
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", [1])));
        var changes = new List<string?>();
        ViewModel.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        ViewModel.ToggleStatusBarCommand.Execute(null);
        Assert.False(ViewModel.IsStatusVisible);
        Assert.Contains(nameof(ViewModel.IsStatusVisible), changes);

        ViewModel.Progress.Begin("Testing…");
        Thread.Sleep(ProgressViewModel.WindowDelay);
        ViewModel.Progress.Update(new OperationProgress(1, 2, null), openWindow: false);
        Assert.True(ViewModel.IsStatusVisible);
        ViewModel.Progress.IsWindowOpen = true;
        Assert.False(ViewModel.IsStatusVisible);
        ViewModel.ToggleStatusBarCommand.Execute(null);
        Assert.True(ViewModel.IsStatusVisible);
    }

    [AvaloniaFact]
    public void The_levels_have_the_names_of_the_settings_and_change_columns_and_width()
    {
        Settings.Level = ControlLevel.Simple;
        var dialog = new CompressDialog(Path.Combine(Root, "a"), "a", Settings);
        dialog.Show();
        LevelSwitch level = dialog.FindControl<LevelSwitch>("LevelBox")!;
        FieldGrid fields = dialog.FindControl<FieldGrid>("Fields")!;
        RadioButton[] names = [.. level.GetVisualDescendants().OfType<RadioButton>()];
        void Choose(int index)
        {
            names[index].IsChecked = true;
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(["Simple", "Advanced", "Professional"], names.Select(n => n.Content));
        Assert.Equal((true, 2, 460.0), (names[0].IsChecked, fields.Columns, dialog.Width));
        Choose(1);
        Assert.Equal((ControlLevel.Advanced, 2, 560.0), (level.Level, fields.Columns, dialog.Width));
        Choose(2);
        Assert.Equal((ControlLevel.Professional, 4, 940.0), (level.Level, fields.Columns, dialog.Width));
        Choose(0);
        Assert.Equal((ControlLevel.Simple, 2, 460.0), (level.Level, fields.Columns, dialog.Width));
        dialog.Close();
    }
}