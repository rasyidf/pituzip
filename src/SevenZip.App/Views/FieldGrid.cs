using Avalonia;
using Avalonia.Controls;

namespace SevenZip.App.Views;

/// <summary>Places fields in two equal columns, row by row. Hidden fields take no space.</summary>
public sealed class FieldGrid : Panel
{
    private const double Gap = 12;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 480 : availableSize.Width;
        foreach (Control child in Children)
        {
            child.Measure(new Size((width - Gap) / 2, double.PositiveInfinity));
        }

        double[] rows = Rows();
        return new Size(width, rows.Sum() + Gap * Math.Max(0, rows.Length - 1));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        double[] rows = Rows();
        double column = (finalSize.Width - Gap) / 2;
        double top = 0;
        int index = 0;
        foreach (Control child in Children.Where(c => c.IsVisible))
        {
            child.Arrange(new Rect(index % 2 * (column + Gap), top, column, rows[index / 2]));
            if (index++ % 2 == 1)
            {
                top += rows[index / 2 - 1] + Gap;
            }
        }

        return finalSize;
    }

    private double[] Rows() => [.. Children.Where(c => c.IsVisible).Chunk(2).Select(r => r.Max(c => c.DesiredSize.Height))];
}