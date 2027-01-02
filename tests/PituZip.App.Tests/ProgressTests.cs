using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.ViewModels;
using PituZip.App.Views;
using PituZip.Engine;

using Rasyidf.Localization;

namespace PituZip.App.Tests;

public sealed class ProgressTests : AppTestBase
{
    private const ulong Megabyte = 1024 * 1024;

    private readonly Clock _clock = new();

    private static OperationProgress At(ulong completed, ulong total = 100 * Megabyte, string? path = "photos/beach.jpg") =>
        new(completed, total, path) { CurrentCompleted = 5, CurrentTotal = 20 };

    [Fact]
    public void Shows_the_current_file_and_everything()
    {
        var progress = new ProgressViewModel(_clock);
        progress.Begin("Creating a.7z…");
        Assert.True(progress is { IsActive: true, IsTotalUnknown: true, IsFileUnknown: true, Summary: "Creating a.7z…", TotalText: "" });

        progress.Update(At(50 * Megabyte), openWindow: true);
        Assert.Equal(("photos/beach.jpg", 25, "25%"), (progress.FileName, progress.FilePercent, progress.FileText));
        Assert.Equal((50, "50%", "50%  Creating a.7z…"), (progress.TotalPercent, progress.TotalText, progress.Summary));
        Assert.Equal($"{ArchiveNode.FormatSize(50 * 1024 * 1024)} of {ArchiveNode.FormatSize(100 * 1024 * 1024)}", progress.SizeText);

        progress.Update(At(50 * Megabyte) with { CurrentTotal = 0 }, openWindow: true);
        Assert.True(progress.IsFileUnknown);
        Assert.Empty(progress.FileText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_window_opens_for_long_work_if_the_user_wants_it(bool wanted)
    {
        var progress = new ProgressViewModel(_clock);
        progress.Begin("Testing…");
        _clock.Advance(0.9);
        progress.Update(At(1), wanted);
        Assert.False(progress.IsLong || progress.IsWindowOpen);

        _clock.Advance(0.2);
        progress.Update(At(2), wanted);
        Assert.True(progress.IsLong);
        Assert.Equal((wanted, !wanted), (progress.IsWindowOpen, progress.CanOpenWindow));

        // Once closed by the user, it stays closed.
        progress.IsWindowOpen = false;
        _clock.Advance(1);
        progress.Update(At(3), wanted);
        Assert.True(progress is { IsWindowOpen: false, CanOpenWindow: true });
    }

    [Fact]
    public void Counting_files_opens_the_window_before_there_is_a_total()
    {
        var progress = new ProgressViewModel(_clock);
        progress.Begin("Analyzing…", countsBytes: false);
        _clock.Advance(60);
        progress.Update(new OperationProgress(1234, 0, "photos/a.jpg"), openWindow: true);
        Assert.True(progress is { IsWindowOpen: true, IsTotalUnknown: true, CountsBytes: false, FileName: "photos/a.jpg" });
        Assert.Equal(Tr.Count("common.count.files", 1234), progress.SizeText);

        // Then samples are compressed, with a total. The minute of counting does not make the estimate longer.
        progress.Update(new OperationProgress(1, 100, "b"), openWindow: true);
        _clock.Advance(1);
        progress.Update(new OperationProgress(11, 100, "b"), openWindow: true);
        Assert.Equal((11, false, "", "–", "10 seconds"),
            (progress.TotalPercent, progress.IsTotalUnknown, progress.SizeText, progress.SpeedText, progress.RemainingText));

        progress.Begin("Testing…");
        Assert.True(progress.CountsBytes);
    }

    [Fact]
    public void Estimates_speed_and_time()
    {
        var progress = new ProgressViewModel(_clock);
        progress.Begin("Creating…");
        for (int i = 1; i <= 10; i++)
        {
            _clock.Advance(1);
            progress.Update(At((ulong)i * Megabyte), openWindow: false);
        }

        Assert.Equal(("0:10", $"{ArchiveNode.FormatSize(1024 * 1024)}/s", "2 minutes"), (progress.ElapsedText, progress.SpeedText, progress.RemainingText));

        // A second pass starts at zero again.
        progress.Update(At(0), openWindow: false);
        Assert.Equal(("–", "–"), (progress.SpeedText, progress.RemainingText));
    }

    [Fact]
    public void A_pause_counts_for_neither_time_nor_speed()
    {
        var progress = new ProgressViewModel(_clock);
        progress.Begin("Creating…");
        _clock.Advance(1);
        progress.Update(At(50 * Megabyte), openWindow: false);
        progress.SetPaused(true);
        Assert.Equal(("Paused", "Continue", "Paused at 50%: Creating…", "–"), (progress.StateText, progress.PauseLabel, progress.Summary, progress.SpeedText));

        _clock.Advance(3600);
        progress.SetPaused(false);
        _clock.Advance(1);
        progress.Update(At(51 * Megabyte), openWindow: false);
        Assert.Equal(("0:02", $"{ArchiveNode.FormatSize(1024 * 1024)}/s", "Pause"), (progress.ElapsedText, progress.SpeedText, progress.PauseLabel));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Work_can_be_held_and_goes_on_or_is_cancelled(bool cancel)
    {
        var content = new byte[60 << 20];
        new Random(1).NextBytes(content);
        string source = Path.Combine(Home, "big.bin"), target = Path.Combine(Root, "big.7z");
        File.WriteAllBytes(source, content);
        Dialogs.Compress = new CompressRequest(target, "7z", CompressionStrength.Fast, null, false);

        // Pauses as the step begins. A slow computer could finish all of it before a test that waits for progress gets its turn.
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.IsBusy) && ViewModel.IsBusy && ViewModel.Status.StartsWith("Creating", StringComparison.Ordinal)
                && !held.Task.IsCompleted)
            {
                ViewModel.TogglePauseCommand.Execute(null);
                held.SetResult();
            }
        };
        Task work = ViewModel.AddOrCompressAsync([source]);
        await held.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Assert.StartsWith("Paused", ViewModel.Status);

        // Threads finish what they are working on, then nothing is written any more.
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        long Written() => Directory.EnumerateFiles(Root).Sum(f => new FileInfo(f).Length);
        long before = Written();
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.Equal(before, Written());
        Assert.False(work.IsCompleted);

        (cancel ? ViewModel.CancelCommand : ViewModel.TogglePauseCommand).Execute(null);
        await work.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Assert.False(ViewModel.Progress.IsPaused);
        Assert.Equal(!cancel, File.Exists(target));
        Assert.Equal(cancel ? "Cancelled" : "Compressed 1 item into big.7z", ViewModel.Status);
    }

    [Theory]
    [InlineData(2, "a few seconds")]
    [InlineData(31, "35 seconds")]
    [InlineData(70, "1 minute")]
    [InlineData(150, "2 minutes")]
    [InlineData(3500, "1 hour")]
    public void Estimates_are_rounded(double seconds, string text) => Assert.Equal(text, ProgressViewModel.About(seconds));

    [Fact]
    public async Task Steps_that_follow_each_other_are_one_piece_of_work()
    {
        var progress = new ProgressViewModel(_clock);
        progress.Begin("1 of 2");
        _clock.Advance(2);
        progress.Update(At(1), openWindow: true);
        Task first = progress.EndAsync();
        progress.Begin("2 of 2");
        await first;
        Assert.True(progress is { IsActive: true, IsWindowOpen: true });

        progress.IsInBackground = true;
        await progress.EndAsync();
        Assert.False(progress.IsActive || progress.IsLong || progress.IsWindowOpen || progress.IsInBackground);
    }

    [Fact]
    public async Task The_app_ends_the_progress_of_its_work()
    {
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        Assert.True(ViewModel.Progress.IsActive);
        await Task.Delay(ProgressViewModel.GapBetweenSteps * 3, TestContext.Current.CancellationToken);
        Assert.False(ViewModel.Progress.IsActive);
    }

    [Fact]
    public async Task The_window_can_stay_open_with_the_result()
    {
        string? result = "Extracted 3 items";
        var progress = new ProgressViewModel(_clock) { Result = () => result };
        void Work()
        {
            progress.Begin("Work");
            progress.IsWindowOpen = true;
            progress.IsGentle = true;
        }

        Work();
        await progress.EndAsync();
        Assert.Equal((true, true, "Extracted 3 items"), (progress.IsDone, progress.IsWindowOpen, progress.DoneText));
        Assert.False(progress.IsActive || progress.IsGentle || progress.CanOpenWindow);

        // Closing it, or other work, ends that.
        progress.IsWindowOpen = false;
        Assert.False(progress.IsDone);
        Work();
        await progress.EndAsync();
        progress.Begin("More");
        Assert.False(progress.IsDone || progress.IsWindowOpen);
        await progress.EndAsync();

        // There is no result if it was stopped, and none if the user does not want it.
        Work();
        await progress.EndAsync(completed: false);
        Assert.False(progress.IsDone || progress.IsWindowOpen);
        result = null;
        Work();
        await progress.EndAsync();
        Assert.False(progress.IsDone || progress.IsWindowOpen);
    }

    [AvaloniaFact]
    public void The_window_has_a_compact_form_and_the_speed_of_the_work()
    {
        (MainWindow main, ProgressPresenter presenter, ProgressViewModel progress) = StartWork();
        ProgressWindow window = presenter.Window!;
        void Click(string name) => window.FindControl<Control>(name)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Control files = window.FindControl<Control>("FileRow")!;
        Assert.True(files.IsVisible);
        Click("CompactButton");
        Assert.False(files.IsVisible);
        Assert.True(window.FindControl<Control>("TotalBar")!.IsVisible);
        Assert.True(new AppSettings(SettingsPath).CompactProgress);

        Click("GentleButton");
        Assert.True(progress.IsGentle);
        Click("FullButton");
        Assert.False(progress.IsGentle);
        main.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_state_and_the_way_out_show_in_both_forms(bool isCompact)
    {
        Settings.CompactProgress = isCompact;
        (MainWindow main, ProgressPresenter presenter, ProgressViewModel progress) = StartWork();
        ProgressWindow window = presenter.Window!;
        T Get<T>(string name) where T : Control => window.FindControl<T>(name)!;
        Assert.False(Get<Control>("StateBadge").IsVisible);
        progress.SetPaused(true);
        Assert.Equal((true, "Paused"), (Get<Control>("StateBadge").IsVisible, Get<TextBlock>("StateText").Text));
        Assert.Contains("accent", Get<Control>("PauseButton").Classes);
        progress.SetPaused(false);
        progress.ShowLoss("No answer", openWindow: true);
        Assert.Equal((true, "Connection lost"), (Get<Control>("StateBadge").IsVisible, Get<TextBlock>("StateText").Text));
        Assert.True(Get<Control>("Loss").IsVisible && Get<Control>("Loss").IsVisualAncestorOf(Get<Control>("TryAgainButton")));
        Assert.False(Get<Control>("PauseButton").IsVisible);
        main.Close();
    }

    [Fact]
    public async Task Gentle_work_still_gets_done()
    {
        string path = CreateZip("big.zip", ("a.bin", new byte[5_000_000]));
        await ViewModel.OpenPathAsync(path);
        ViewModel.Progress.IsGentle = true;
        Dialogs.Extract = new PituZip.App.Services.ExtractRequest(Output, PituZip.Engine.OverwriteMode.Skip);
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Equal(["a.bin"], OutputFiles());
    }

    [Fact]
    public void The_status_bar_says_how_far_it_is()
    {
        var progress = new ProgressViewModel(_clock);
        progress.Begin("Work");
        Assert.Empty(progress.FactsText);
        progress.Update(new OperationProgress(0, 1000_000, "a"), openWindow: false);
        _clock.Advance(1);
        progress.Update(new OperationProgress(100_000, 1000_000, "a"), openWindow: false);
        Assert.Matches(@"^10% · .+/s · 10 seconds left$", progress.FactsText);
        progress.SetPaused(true);
        Assert.Equal("10% · Paused", progress.FactsText);
    }

    [Fact]
    public void The_choice_is_remembered()
    {
        Assert.True(Settings.ShowProgressWindow);
        Settings.ShowProgressWindow = false;
        Assert.False(new AppSettings(SettingsPath).ShowProgressWindow);
    }

    [AvaloniaFact]
    public async Task The_window_and_the_icon_follow_the_work()
    {
        (MainWindow main, ProgressPresenter presenter, ProgressViewModel progress) = StartWork();
        ProgressWindow window = presenter.Window!;
        Assert.True(window.IsVisible && presenter.Icon.IsVisible);
        Assert.Equal(progress.FilePercent, window.FindControl<ProgressBar>("FileBar")!.Value);
        Assert.Equal(progress.TotalPercent, window.FindControl<ProgressBar>("TotalBar")!.Value);
        Assert.Contains("Creating…", presenter.Icon.ToolTipText);

        // Closing it does not stop the work, and it can be opened again.
        window.Close();
        Assert.False(progress.IsWindowOpen);
        Assert.True(presenter.Icon.IsVisible);
        ViewModel.ShowProgressCommand.Execute(null);
        Assert.NotNull(presenter.Window);

        await progress.EndAsync();
        Assert.Null(presenter.Window);
        Assert.False(presenter.Icon.IsVisible);
        Assert.True(main.IsVisible);
        main.Close();
    }

    [AvaloniaFact]
    public async Task The_background_hides_everything_but_the_icon()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "The window is only minimized there.");
        (MainWindow main, ProgressPresenter presenter, ProgressViewModel progress) = StartWork();
        progress.IsInBackground = true;
        Assert.Null(presenter.Window);
        Assert.False(main.IsVisible);
        Assert.True(presenter.Icon.IsVisible);

        progress.IsInBackground = false;
        Assert.True(main.IsVisible);
        Assert.NotNull(presenter.Window);

        // A question needs the window, wherever it comes from.
        progress.IsInBackground = true;
        ProgressPresenter.BringBack(main);
        Assert.True(main.IsVisible);
        Assert.False(progress.IsInBackground);

        // The app must not stay hidden without an icon to bring it back.
        progress.IsInBackground = true;
        await progress.EndAsync();
        Assert.True(main.IsVisible);
        Assert.Null(presenter.Window);
        Assert.False(presenter.Icon.IsVisible);
        main.Close();
    }

    [AvaloniaFact]
    public void The_icon_has_a_picture_for_every_step()
    {
        Assert.Equal((0, ProgressIcon.Steps / 2, ProgressIcon.Steps), (ProgressIcon.StepOf(0), ProgressIcon.StepOf(50), ProgressIcon.StepOf(100)));
        for (int i = 0; i <= ProgressIcon.Steps; i++)
        {
            Assert.Equal(44, ProgressIcon.Draw(i).PixelSize.Width);
        }
    }

    private (MainWindow Main, ProgressPresenter Presenter, ProgressViewModel Progress) StartWork()
    {
        var viewModel = ViewModel;
        var main = new MainWindow { DataContext = viewModel };
        main.Show();
        var presenter = new ProgressPresenter(main, viewModel);
        viewModel.Progress.Begin("Creating…");
        Thread.Sleep(ProgressViewModel.WindowDelay);
        viewModel.Progress.Update(At(30 * Megabyte), openWindow: true);
        Dispatcher.UIThread.RunJobs();
        return (main, presenter, viewModel.Progress);
    }

    private sealed class Clock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => _now;

        public void Advance(double seconds) => _now += (long)(seconds * 1000);
    }
}