using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace PituZip.App.Views;

/// <summary>
/// Marks the row that the arrow keys start from with the class "current", so that the style can draw a line round all of it.
/// The list itself only marks one cell.
/// </summary>
public sealed class RowFocus
{
    private const string CurrentRow = "current";

    /// <summary>True for the cell that the list marks. The style sets it.</summary>
    public static readonly AttachedProperty<bool> IsCurrentProperty = AvaloniaProperty.RegisterAttached<RowFocus, DataGridCell, bool>("IsCurrent");

    static RowFocus()
    {
        IsCurrentProperty.Changed.AddClassHandler<DataGridCell>((cell, _) => MarkRow(cell));

        // In a new list, the cell can be marked before it is part of its row.
        Control.LoadedEvent.AddClassHandler<DataGridCell>((cell, _) => MarkRow(cell));
    }

    private RowFocus() { }

    /// <summary>Tells if the arrow keys start from the row of a cell.</summary>
    public static bool GetIsCurrent(DataGridCell cell) => cell.GetValue(IsCurrentProperty);

    /// <summary>Marks a cell as the one that the arrow keys start from.</summary>
    public static void SetIsCurrent(DataGridCell cell, bool value) => cell.SetValue(IsCurrentProperty, value);

    private static void MarkRow(DataGridCell cell)
    {
        // Within a row, the new cell may be marked before the old one is cleared, so look at all of them.
        if (cell.FindAncestorOfType<DataGridRow>() is { } row)
        {
            row.Classes.Set(CurrentRow, row.GetVisualDescendants().OfType<DataGridCell>().Any(GetIsCurrent));
        }
    }
}