using Avalonia.Controls;

using SevenZip.Plugins;

namespace SevenZip.App.Views;

/// <summary>Switches a dialog between few and many controls.</summary>
public sealed partial class LevelPicker : UserControl
{
    private ControlLevel _level;

    /// <summary>Creates the picker, set to <see cref="ControlLevel.Simple"/>.</summary>
    public LevelPicker()
    {
        InitializeComponent();
        Simple.IsChecked = true;
        foreach ((int index, RadioButton button) in Buttons.Index())
        {
            // The old button is still checked while this runs, so the level cannot be read from the buttons.
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked == true && _level != (ControlLevel)index)
                {
                    _level = (ControlLevel)index;
                    LevelChanged?.Invoke(this, EventArgs.Empty);
                }
            };
        }
    }

    /// <summary>Raised after another level was chosen.</summary>
    public event EventHandler? LevelChanged;

    /// <summary>The chosen level.</summary>
    public ControlLevel Level
    {
        get => _level;
        set => Buttons[(int)value].IsChecked = true;
    }

    private RadioButton[] Buttons => [Simple, Advanced, Professional];
}