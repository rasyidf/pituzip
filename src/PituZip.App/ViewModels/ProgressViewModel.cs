using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using PituZip.App.Models;
using PituZip.Engine;

namespace PituZip.App.ViewModels;

/// <summary>What the progress window and the icon in the menu bar show about running work.</summary>
/// <param name="time">The clock.</param>
public sealed partial class ProgressViewModel(TimeProvider time) : ObservableObject
{
    /// <summary>Work that takes less than this gets no window.</summary>
    internal static readonly TimeSpan WindowDelay = TimeSpan.FromSeconds(1);

    /// <summary>Steps with less than this between them are one piece of work, such as the archives of a batch.</summary>
    internal static readonly TimeSpan GapBetweenSteps = TimeSpan.FromMilliseconds(400);

    // Often enough to notice a change of speed, but slow enough to read the numbers.
    private static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(500);

    private int _step;
    private long _started;
    private long _paused;
    private long _sampled;
    private ulong _sampledBytes;
    private double _bytesPerSecond;
    private ulong _lastBytes;

    /// <summary>What is being done, such as "Creating photos.7z…".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial string Heading { get; private set; } = string.Empty;

    /// <summary>Path of the current file, or empty if it is unknown.</summary>
    [ObservableProperty]
    public partial string FileName { get; private set; } = string.Empty;

    /// <summary>How much of the current file is done.</summary>
    [ObservableProperty]
    public partial double FilePercent { get; private set; }

    /// <summary>True if it is not known how far the current file is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileText))]
    public partial bool IsFileUnknown { get; private set; } = true;

    /// <summary>How much of everything is done.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(TotalText), nameof(FactsText))]
    public partial double TotalPercent { get; private set; }

    /// <summary>True if it is not known how far this is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(TotalText), nameof(FactsText))]
    public partial bool IsTotalUnknown { get; private set; } = true;

    /// <summary>True if the progress is in bytes. Otherwise it is a number of files, with no progress in a file and no speed.</summary>
    [ObservableProperty]
    public partial bool CountsBytes { get; private set; } = true;

    /// <summary>Finished and whole size, such as "1.2 GB of 3 GB", or the number of files found so far.</summary>
    [ObservableProperty]
    public partial string SizeText { get; private set; } = string.Empty;

    /// <summary>Time since the work began.</summary>
    [ObservableProperty]
    public partial string ElapsedText { get; private set; } = string.Empty;

    /// <summary>Estimated time to the end, or a dash if there is no estimate.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FactsText))]
    public partial string RemainingText { get; private set; } = "–";

    /// <summary>Bytes per second, or a dash while it is unknown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FactsText))]
    public partial string SpeedText { get; private set; } = "–";

    /// <summary>True from the first step to shortly after the last one.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; private set; }

    /// <summary>True if the work takes long enough for a window and an icon in the menu bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenWindow), nameof(CanPause))]
    public partial bool IsLong { get; private set; }

    /// <summary>True while the progress window should be shown. The user can close it without stopping the work.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenWindow))]
    public partial bool IsWindowOpen { get; set; }

    /// <summary>True while the window stays open after the work, to show the result.</summary>
    [ObservableProperty]
    public partial bool IsDone { get; private set; }

    /// <summary>What was done, while <see cref="IsDone"/>.</summary>
    [ObservableProperty]
    public partial string DoneText { get; private set; } = string.Empty;

    /// <summary>Gives the text for the window to stay open with, or null if it should close when the work is done.</summary>
    internal Func<string?>? Result { get; init; }

    /// <summary>True if the work rests now and then, so that other apps stay fast. It is for the running work only.</summary>
    [ObservableProperty]
    public partial bool IsGentle { get; set; }

    /// <summary>True if there is a window to open that is not open.</summary>
    public bool CanOpenWindow => IsLong && !IsWindowOpen;

    /// <summary>True while the user holds the work.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(PauseLabel), nameof(StateText), nameof(FactsText))]
    public partial bool IsPaused { get; private set; }

    /// <summary>Why the connection to a server was lost, or null if it was not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(StateText), nameof(FactsText), nameof(IsLost), nameof(CanPause))]
    public partial string? LossReason { get; private set; }

    /// <summary>True while the work waits for the user to try the connection again.</summary>
    public bool IsLost => LossReason is not null;

    /// <summary>True if the work can be held. Without a connection it is already.</summary>
    public bool CanPause => IsLong && !IsLost;

    /// <summary>Label of the button that holds the work or goes on with it.</summary>
    public string PauseLabel => IsPaused ? Tr.Get("progress.buttons.continue") : Tr.Get("progress.buttons.pause");

    /// <summary>Says that the work is held or has no connection, or nothing.</summary>
    public string StateText => IsLost ? Tr.Get("progress.states.lost") : IsPaused ? Tr.Get("progress.states.paused") : string.Empty;

    /// <summary>True while the app is out of the way, with only the icon in the menu bar.</summary>
    [ObservableProperty]
    public partial bool IsInBackground { get; set; }

    /// <summary>Percentage of the current file as text.</summary>
    public string FileText => IsFileUnknown ? string.Empty : Percent(FilePercent);

    /// <summary>Percentage of everything as text.</summary>
    public string TotalText => IsTotalUnknown ? string.Empty : Percent(TotalPercent);

    /// <summary>Percentage, speed and time left as one line for the status bar, without those that are unknown.</summary>
    public string FactsText => string.Join(" · ", new[]
    {
        TotalText,
        StateText,
        SpeedText == "–" ? string.Empty : SpeedText,
        RemainingText == "–" ? string.Empty : Tr.Get("progress.remaining.left", RemainingText),
    }.Where(t => t.Length > 0));

    /// <summary>One line for the menu bar.</summary>
    public string Summary => IsLost ? $"{StateText}  {Heading}" : (IsPaused, IsTotalUnknown) switch
    {
        (true, true) => Tr.Get("progress.states.pausedWith", Heading),
        (true, false) => Tr.Get("progress.states.pausedAt", Percent(TotalPercent), Heading),
        (false, true) => Heading,
        _ => $"{Percent(TotalPercent)}  {Heading}",
    };

    /// <summary>Starts a step.</summary>
    /// <param name="heading">What it does.</param>
    /// <param name="countsBytes">False if the progress is a number of files.</param>
    internal void Begin(string heading, bool countsBytes = true)
    {
        CountsBytes = countsBytes;
        _step++;
        if (IsDone)
        {
            IsWindowOpen = false;
        }

        if (!IsActive)
        {
            _started = time.GetTimestamp();
            ElapsedText = Duration(TimeSpan.Zero);
            IsActive = true;
        }

        Heading = heading;
        FileName = string.Empty;
        FilePercent = 0;
        IsFileUnknown = true;
        TotalPercent = 0;
        IsTotalUnknown = true;
        SizeText = string.Empty;
        Restart(0);
    }

    /// <summary>Shows how far the step is.</summary>
    /// <param name="value">The last report.</param>
    /// <param name="openWindow">Whether to open the window once this takes long.</param>
    internal void Update(OperationProgress value, bool openWindow)
    {
        TimeSpan elapsed = time.GetElapsedTime(_started);
        ElapsedText = Duration(elapsed);
        if (value.Total == 0)
        {
            if (!CountsBytes)
            {
                FileName = value.CurrentPath ?? string.Empty;
                SizeText = value.Completed == 0 ? string.Empty : Tr.Count("common.count.files", (int)Math.Min(value.Completed, int.MaxValue));
                OpenIfLong(elapsed, openWindow);
            }

            return;
        }

        if (IsTotalUnknown && !CountsBytes)
        {
            // The time spent on counting says nothing about the rest.
            Restart(value.Completed);
        }

        _lastBytes = value.Completed;
        IsTotalUnknown = false;
        TotalPercent = PercentOf(value.Completed, value.Total);
        FileName = value.CurrentPath ?? string.Empty;
        FilePercent = PercentOf(value.CurrentCompleted, value.CurrentTotal);
        IsFileUnknown = value.CurrentTotal == 0;
        OnPropertyChanged(nameof(FileText));
        SizeText = CountsBytes ? Tr.Get("common.phrases.partOf", Bytes(Math.Min(value.Completed, value.Total)), Bytes(value.Total)) : string.Empty;
        Measure(value);
        OpenIfLong(elapsed, openWindow);
    }

    private void OpenIfLong(TimeSpan elapsed, bool openWindow)
    {
        if (!IsLong && elapsed >= WindowDelay)
        {
            IsLong = true;
            IsWindowOpen |= openWindow;
        }
    }

    /// <summary>Stops or restarts the clock. The time in between counts neither for the duration nor for the speed.</summary>
    internal void SetPaused(bool paused)
    {
        if (paused == IsPaused)
        {
            return;
        }

        if (paused)
        {
            _paused = time.GetTimestamp();
            SpeedText = "–";
            RemainingText = "–";
        }
        else
        {
            _started += time.GetTimestamp() - _paused;
            Restart(_lastBytes);
        }

        IsPaused = paused;
    }

    /// <summary>Shows that the connection was lost, or is back. The window opens for it, as the work cannot go on alone.</summary>
    /// <param name="reason">Why, or null if it is back.</param>
    /// <param name="openWindow">Whether to open the window.</param>
    internal void ShowLoss(string? reason, bool openWindow)
    {
        if (reason == LossReason)
        {
            return;
        }

        LossReason = reason;
        Restart(_lastBytes);
        if (reason is not null)
        {
            IsLong = true;
            IsWindowOpen |= openWindow;
        }
    }

    /// <summary>Says that the user stopped it, until it has.</summary>
    internal void ShowCancelling() => Heading = Tr.Get("status.cancelling");

    /// <summary>Ends a step. If no other one follows soon, the work is done.</summary>
    /// <param name="completed">False if it failed or was stopped. There is no result to show then.</param>
    internal async Task EndAsync(bool completed = true)
    {
        int step = _step;
        await Task.Delay(GapBetweenSteps);
        if (step == _step)
        {
            Finish(completed);
        }
    }

    partial void OnIsWindowOpenChanged(bool value) => IsDone &= value;

    private void Finish(bool completed)
    {
        IsPaused = false;
        LossReason = null;
        IsGentle = false;
        if (completed && IsWindowOpen && !IsInBackground && Result?.Invoke() is { } text)
        {
            DoneText = text;
            SizeText = string.Empty;
            TotalPercent = 100;
            IsTotalUnknown = false;
            IsDone = true;
        }
        else
        {
            IsWindowOpen = false;
        }

        IsLong = false;
        IsActive = false;
        IsInBackground = false;
    }

    private void Measure(OperationProgress value)
    {
        TimeSpan passed = time.GetElapsedTime(_sampled);
        if (value.Completed < _sampledBytes)
        {
            // A second pass over the same data, such as the encryption of a finished archive.
            Restart(value.Completed);
        }
        else if (passed >= SampleInterval)
        {
            double speed = (value.Completed - _sampledBytes) / passed.TotalSeconds;
            _bytesPerSecond = _bytesPerSecond == 0 ? speed : 0.8 * _bytesPerSecond + 0.2 * speed;
            _sampled = time.GetTimestamp();
            _sampledBytes = value.Completed;
            SpeedText = _bytesPerSecond < 1 || !CountsBytes ? "–" : $"{Bytes((ulong)_bytesPerSecond)}/s";
            double seconds = _bytesPerSecond < 1 ? double.PositiveInfinity : (value.Total - Math.Min(value.Completed, value.Total)) / _bytesPerSecond;
            RemainingText = seconds > TimeSpan.FromDays(2).TotalSeconds ? "–" : About(seconds);
        }
    }

    private void Restart(ulong completed)
    {
        _sampled = time.GetTimestamp();
        _sampledBytes = completed;
        _bytesPerSecond = 0;
        SpeedText = "–";
        RemainingText = "–";
    }

    /// <summary>An estimate in words. It is rounded, because more digits would only change all the time.</summary>
    internal static string About(double seconds) => seconds switch
    {
        < 5 => Tr.Get("progress.remaining.fewSeconds"),
        < 55 => Tr.Get("progress.remaining.seconds", Math.Ceiling(seconds / 5) * 5),
        < 90 => Tr.Get("progress.remaining.minute"),
        < 55 * 60 => Tr.Get("progress.remaining.minutes", Math.Round(seconds / 60)),
        < 90 * 60 => Tr.Get("progress.remaining.hour"),
        _ => Tr.Get("progress.remaining.hours", Math.Round(seconds / 3600, 1).ToString("0.#", CultureInfo.CurrentCulture)),
    };

    private static string Duration(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{time:m\\:ss}";

    private static string Bytes(ulong value) => ArchiveNode.FormatSize((long)Math.Min(value, long.MaxValue));

    private static double PercentOf(ulong part, ulong whole) => whole == 0 ? 0 : Math.Min(100, 100.0 * part / whole);

    // Rounded down, so that 100% means done.
    private static string Percent(double value) => $"{Math.Floor(value).ToString("N0", CultureInfo.CurrentCulture)}%";
}