using Avalonia;
using Avalonia.Controls;

namespace SevenZip.App.Views;

/// <summary>Places fields in equal columns, row by row. Hidden fields take no space.</summary>
public sealed class FieldGrid : Panel
{
    /// <summary>Defines the <see cref="Columns"/> property.</summary>
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<FieldGrid, int>(nameof(Columns), 2, validate: v => v > 0);

    private const double Gap = 12;

    static FieldGrid() => AffectsMeasure<FieldGrid>(ColumnsProperty);

    /// <summary>Number of columns.</summary>
    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 480 : availableSize.Width;
        foreach (Control child in Children)
        {
            child.Measure(new Size(ColumnWidth(width), double.PositiveInfinity));
        }

        double[] rows = Rows();
        return new Size(width, rows.Sum() + Gap * Math.Max(0, rows.Length - 1));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        double[] rows = Rows();
        double column = ColumnWidth(finalSize.Width);
        double top = 0;
        foreach ((int index, Control child) in Children.Where(c => c.IsVisible).Index())
        {
            (int row, int place) = Math.DivRem(index, Columns);
            if (place == 0 && row > 0)
            {
                top += rows[row - 1] + Gap;
            }

            child.Arrange(new Rect(place * (column + Gap), top, column, rows[row]));
        }

        return finalSize;
    }

    private double ColumnWidth(double width) => Math.Max(0, (width - Gap * (Columns - 1)) / Columns);

    private double[] Rows() => [.. Children.Where(c => c.IsVisible).Chunk(Columns).Select(r => r.Max(c => c.DesiredSize.Height))];
}