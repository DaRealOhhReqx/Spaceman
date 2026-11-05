using System.Windows;
using System.Windows.Media;

namespace Spaceman.Wpf.Controls;

/// <summary>
/// The window background: a deep-space gradient, two soft nebulae and a field of stars (always the same ones,
/// so the sky does not jump when the window is resized).
/// </summary>
public sealed class StarField : FrameworkElement
{
    private static readonly Brush Sky = Frozen(new LinearGradientBrush(
        Color.FromRgb(0x09, 0x0D, 0x2C), Color.FromRgb(0x03, 0x05, 0x12), 90));

    private static readonly Brush VioletNebula = Nebula(Color.FromArgb(0x58, 0x7C, 0x5C, 0xFF));
    private static readonly Brush BlueNebula = Nebula(Color.FromArgb(0x44, 0x1E, 0x8F, 0xFF));
    private static readonly Brush PinkNebula = Nebula(Color.FromArgb(0x22, 0xE0, 0x5A, 0xB5));

    private static readonly Brush[] StarBrushes =
    {
        Frozen(new SolidColorBrush(Color.FromArgb(70, 225, 232, 255))),
        Frozen(new SolidColorBrush(Color.FromArgb(110, 225, 232, 255))),
        Frozen(new SolidColorBrush(Color.FromArgb(150, 235, 240, 255))),
        Frozen(new SolidColorBrush(Color.FromArgb(190, 255, 244, 225))),
        Frozen(new SolidColorBrush(Color.FromArgb(225, 255, 255, 255))),
        Frozen(new SolidColorBrush(Color.FromArgb(170, 190, 215, 255))),
    };

    private static readonly Brush SparkleGlow = Frozen(new RadialGradientBrush(
        Color.FromArgb(120, 190, 200, 255), Color.FromArgb(0, 190, 200, 255)));

    private static readonly Pen SparklePen = FrozenPen(Color.FromArgb(190, 235, 240, 255), 0.8);

    private static readonly Star[] Stars = MakeStars(700);

    private readonly record struct Star(double X, double Y, double Radius, int Brush, bool Sparkle);

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 1 || height < 1)
        {
            return;
        }

        dc.DrawRectangle(Sky, null, new Rect(0, 0, width, height));
        dc.DrawEllipse(VioletNebula, null, new Point(width * 0.9, height * 0.02), width * 0.55, height * 0.8);
        dc.DrawEllipse(BlueNebula, null, new Point(width * 0.03, height * 0.98), width * 0.45, height * 0.65);
        dc.DrawEllipse(PinkNebula, null, new Point(width * 0.55, height * 0.6), width * 0.3, height * 0.28);

        var count = (int)Math.Clamp(width * height / 4200, 120, Stars.Length);
        for (var i = 0; i < count; i++)
        {
            var star = Stars[i];
            var center = new Point(star.X * width, star.Y * height);
            if (star.Sparkle)
            {
                var reach = star.Radius * 5;
                dc.DrawEllipse(SparkleGlow, null, center, reach, reach);
                dc.DrawLine(SparklePen, new Point(center.X - reach, center.Y), new Point(center.X + reach, center.Y));
                dc.DrawLine(SparklePen, new Point(center.X, center.Y - reach), new Point(center.X, center.Y + reach));
            }

            dc.DrawEllipse(StarBrushes[star.Brush], null, center, star.Radius, star.Radius);
        }
    }

    private static Star[] MakeStars(int count)
    {
        var random = new Random(20251105);
        var stars = new Star[count];
        for (var i = 0; i < count; i++)
        {
            var size = random.NextDouble();
            var radius = size < 0.8 ? 0.5 + size * 0.5 : size < 0.97 ? 0.9 + (size - 0.8) * 4 : 1.6 + (size - 0.97) * 25;
            stars[i] = new Star(random.NextDouble(), random.NextDouble(), radius, random.Next(StarBrushes.Length), size > 0.988);
        }

        return stars;
    }

    private static Brush Nebula(Color color)
    {
        var edge = Color.FromArgb(0, color.R, color.G, color.B);
        return Frozen(new RadialGradientBrush(color, edge));
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color, double thickness)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
