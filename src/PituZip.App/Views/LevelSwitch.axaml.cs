using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

using PituZip.Plugins;

namespace PituZip.App.Views;

/// <summary>The choice of a <see cref="ControlLevel"/> at the top of a dialog, with the same names as in the settings. It also sizes the dialog.</summary>
public sealed partial class LevelSwitch : UserControl
{
    /// <summary>Creates the switch, set to <see cref="ControlLevel.Simple"/>.</summary>
    public LevelSwitch()
    {
        InitializeComponent();
        Picker.LevelChanged += (_, _) => LevelChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised after another level was chosen.</summary>
    public event EventHandler? LevelChanged;

    /// <summary>The chosen level.</summary>
    public ControlLevel Level
    {
        get => Picker.Level;
        set => Picker.Level = value;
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
}