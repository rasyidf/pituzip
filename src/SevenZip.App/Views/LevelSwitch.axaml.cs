using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

using SevenZip.Plugins;

namespace SevenZip.App.Views;

/// <summary>The Less and More buttons at the top of a dialog. Each goes one <see cref="ControlLevel"/> down or up.</summary>
public sealed partial class LevelSwitch : UserControl
{
    private ControlLevel _level;

    /// <summary>Creates the switch, set to <see cref="ControlLevel.Simple"/>.</summary>
    public LevelSwitch()
    {
        InitializeComponent();
        LessButton.Click += (_, _) => Level--;
        MoreButton.Click += (_, _) => Level++;
        UpdateButtons();
    }

    /// <summary>Raised after another level was chosen.</summary>
    public event EventHandler? LevelChanged;

    /// <summary>The chosen level.</summary>
    public ControlLevel Level
    {
        get => _level;
        set
        {
            if (_level != value && Enum.IsDefined(value))
            {
                _level = value;
                UpdateButtons();
                LevelChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Columns for the fields of a dialog at a level.</summary>
    internal static int Columns(ControlLevel level) => level == ControlLevel.Professional ? 4 : 2;

    /// <summary>Makes a dialog as wide as a level needs. If it is on screen, its middle stays where it is.</summary>
    internal static void Resize(Window dialog, ControlLevel level)
    {
        double width = level switch { ControlLevel.Professional => 940, ControlLevel.Advanced => 560, _ => 460 };
        double change = width - dialog.Width;
        dialog.Width = width;
        if (!dialog.IsVisible || double.IsNaN(change) || change == 0)
        {
            return;
        }

        double scale = dialog.DesktopScaling;
        int left = dialog.Position.X - (int)(change / 2 * scale);
        if (dialog.Screens.ScreenFromWindow(dialog) is Screen { WorkingArea: var area })
        {
            left = Math.Max(area.X, Math.Min(left, area.Right - (int)(width * scale)));
        }

        dialog.Position = new PixelPoint(left, dialog.Position.Y);
    }

    private void UpdateButtons()
    {
        LessButton.IsEnabled = _level > ControlLevel.Simple;
        MoreButton.IsEnabled = _level < ControlLevel.Professional;
        ToolTip.SetTip(LessButton, _level == ControlLevel.Professional ? Tr.Get("levels.lessTip") : Tr.Get("levels.leastTip"));
        ToolTip.SetTip(MoreButton, _level == ControlLevel.Simple ? Tr.Get("levels.moreTip") : Tr.Get("levels.mostTip"));
    }
}