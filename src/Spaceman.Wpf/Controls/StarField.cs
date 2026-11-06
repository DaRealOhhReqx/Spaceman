using System.Windows;
using System.Windows.Media;

namespace Spaceman.Wpf.Controls;

/// <summary>
/// The window background: a calm dark gradient with a thin field of faint stars (always the same ones, so the sky
/// does not jump when the window is resized). Static: nothing moves here.
/// </summary>
public sealed class StarField : FrameworkElement
{
    private static readonly Brush Sky = Frozen(new LinearGradientBrush(
        Color.FromRgb(0x0E, 0x13, 0x1D), Color.FromRgb(0x08, 0x0B, 0x11), 90));

    private static readonly Brush[] StarBrushes =
    {
        Frozen(new SolidColorBrush(Color.FromArgb(40, 200, 210, 230))),
        Frozen(new SolidColorBrush(Color.FromArgb(65, 200, 210, 230))),
        Frozen(new SolidColorBrush(Color.FromArgb(95, 215, 222, 238))),
        Frozen(new SolidColorBrush(Color.FromArgb(130, 230, 235, 245))),
    };

    private static readonly Star[] Stars = MakeStars(500);

    private readonly record struct Star(double X, double Y, double Radius, int Brush);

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
        var count = (int)Math.Clamp(width * height / 7000, 80, Stars.Length);
        for (var i = 0; i < count; i++)
        {
            var star = Stars[i];
            dc.DrawEllipse(StarBrushes[star.Brush], null, new Point(star.X * width, star.Y * height), star.Radius, star.Radius);
        }
    }

    private static Star[] MakeStars(int count)
    {
        var random = new Random(20251105);
        var stars = new Star[count];
        for (var i = 0; i < count; i++)
        {
            var size = random.NextDouble();
            var radius = size < 0.85 ? 0.5 + size * 0.4 : 0.9 + (size - 0.85) * 3;
            stars[i] = new Star(random.NextDouble(), random.NextDouble(), radius, random.Next(StarBrushes.Length));
        }

        return stars;
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
