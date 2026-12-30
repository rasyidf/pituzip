using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace SevenZip.App.Views;

/// <summary>A part of a <see cref="PieChart"/>.</summary>
/// <param name="Name">What it is.</param>
/// <param name="Value">Its size; parts of 0 are not drawn.</param>
/// <param name="ValueText">The size for display.</param>
/// <param name="BrushKey">Name of the brush resource.</param>
public sealed record PieSlice(string Name, double Value, string ValueText, string BrushKey);

/// <summary>A ring that shows parts of a whole, clockwise from the top. The part below the pointer has a tooltip.</summary>
public sealed class PieChart : Control
{
    /// <summary>Defines the <see cref="Slices"/> property.</summary>
    public static readonly StyledProperty<IReadOnlyList<PieSlice>> SlicesProperty =
        AvaloniaProperty.Register<PieChart, IReadOnlyList<PieSlice>>(nameof(Slices), []);

    private const double Thickness = 24;
    private const double Gap = 2;

    static PieChart() => AffectsRender<PieChart>(SlicesProperty);

    /// <summary>Creates an empty chart.</summary>
    public PieChart() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>The parts, in the order they are drawn.</summary>
    public IReadOnlyList<PieSlice> Slices
    {
        get => GetValue(SlicesProperty);
        set => SetValue(SlicesProperty, value);
    }

    private double Total => Slices.Sum(s => Math.Max(0, s.Value));

    private double Radius => (Math.Min(Bounds.Width, Bounds.Height) - Thickness) / 2;

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        // Something has to be drawn below the pointer for it to be noticed.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        double total = Total;
        double radius = Radius;
        if (total <= 0 || radius <= 0)
        {
            return;
        }

        Point center = new Rect(Bounds.Size).Center;
        PieSlice[] drawn = [.. Slices.Where(s => s.Value > 0)];
        double gap = drawn.Length > 1 ? Gap / radius : 0;
        double start = -Math.PI / 2;
        foreach (PieSlice slice in drawn)
        {
            double angle = slice.Value / total * 2 * Math.PI;
            IBrush brush = this.TryFindResource(slice.BrushKey, ActualThemeVariant, out object? found) && found is IBrush known ? known : Brushes.Gray;
            var pen = new Pen(brush, Thickness);
            if (drawn.Length == 1)
            {
                context.DrawEllipse(null, pen, center, radius, radius);
            }
            else
            {
                // A tiny part stays visible, but does not cover its neighbors.
                double from = start + Math.Min(gap, angle / 2) / 2;
                double to = start + angle - Math.Min(gap, angle / 2) / 2;
                var arc = new StreamGeometry();
                using (StreamGeometryContext draw = arc.Open())
                {
                    draw.BeginFigure(PointAt(from), isFilled: false);
                    draw.ArcTo(PointAt(to), new Size(radius, radius), 0, to - from > Math.PI, SweepDirection.Clockwise);
                    draw.EndFigure(false);
                }

                context.DrawGeometry(null, pen, arc);
            }

            start += angle;
        }

        Point PointAt(double angle) => center + new Point(Math.Cos(angle), Math.Sin(angle)) * radius;
    }

    /// <summary>The part at a position, or null.</summary>
    internal PieSlice? SliceAt(Point position)
    {
        Point way = position - new Rect(Bounds.Size).Center;
        double distance = Math.Sqrt(way.X * way.X + way.Y * way.Y);
        if (Total <= 0 || Math.Abs(distance - Radius) > Thickness / 2)
        {
            return null;
        }

        double part = (Math.Atan2(way.X, -way.Y) / (2 * Math.PI) + 1) % 1 * Total;
        foreach (PieSlice slice in Slices.Where(s => s.Value > 0))
        {
            if ((part -= slice.Value) <= 0)
            {
                return slice;
            }
        }

        return null;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        PieSlice? slice = SliceAt(e.GetPosition(this));
        ToolTip.SetTip(this, slice is null ? null : $"{slice.Name}: {slice.ValueText}");
        ToolTip.SetIsOpen(this, slice is not null);
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ToolTip.SetIsOpen(this, false);
    }
}