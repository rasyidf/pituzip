using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace SevenZip.App.Views;

/// <summary>Draws the ring in the menu bar or notification area that fills up while work runs.</summary>
internal static class ProgressIcon
{
    /// <summary>The icon only changes this often, as a small ring cannot show more.</summary>
    internal const int Steps = 24;

    private const int Size = 44;
    private const double Thickness = 7;

    // macOS colors the icon itself, to fit the menu bar. Others show it as it is, on a light or dark bar.
    private static readonly Color Ink = OperatingSystem.IsMacOS() ? Colors.Black : Color.FromRgb(0x2F, 0x7F, 0xE0);

    /// <summary>The number of filled parts for a percentage.</summary>
    internal static int StepOf(double percent) => (int)(Math.Clamp(percent, 0, 100) / 100 * Steps);

    /// <summary>Creates the icon.</summary>
    /// <param name="step">Number of filled parts, up to <see cref="Steps"/>.</param>
    internal static WindowIcon Create(int step) => new(Draw(step));

    internal static Bitmap Draw(int step)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(Size, Size));
        using DrawingContext context = bitmap.CreateDrawingContext();
        var center = new Point(Size / 2.0, Size / 2.0);
        double radius = (Size - Thickness) / 2 - 2;
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Ink, 0.35), Thickness), center, radius, radius);
        var pen = new Pen(new SolidColorBrush(Ink), Thickness);
        if (step >= Steps)
        {
            context.DrawEllipse(null, pen, center, radius, radius);
        }
        else if (step > 0)
        {
            double angle = 2 * Math.PI * step / Steps;
            var arc = new StreamGeometry();
            using (StreamGeometryContext draw = arc.Open())
            {
                draw.BeginFigure(center - new Point(0, radius), isFilled: false);
                draw.ArcTo(center + new Point(Math.Sin(angle), -Math.Cos(angle)) * radius, new Size(radius, radius), 0, angle > Math.PI, SweepDirection.Clockwise);
                draw.EndFigure(false);
            }

            context.DrawGeometry(null, pen, arc);
        }

        return bitmap;
    }
}