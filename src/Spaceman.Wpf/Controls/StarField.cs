using System.Windows;
using System.Windows.Media;

namespace Spaceman.Wpf.Controls;

/// <summary>
/// The window background: indigo-black space with two soft nebula clouds, the dark limb of a planet in the lower
/// right with a thin atmosphere, and a fine field of stars (always the same ones, so the sky does not jump when the
/// window is resized). Static: nothing moves here. The glass panels let a little of it shine through.
/// </summary>
public sealed class StarField : FrameworkElement
{
    private static readonly Brush Sky = Frozen(new LinearGradientBrush(
        Color.FromRgb(0x0B, 0x0F, 0x22), Color.FromRgb(0x05, 0x07, 0x0F), 90));

    private static readonly Brush IndigoNebula = Nebula(Color.FromArgb(0x2E, 0x4A, 0x4F, 0xC8));
    private static readonly Brush TealNebula = Nebula(Color.FromArgb(0x1C, 0x2A, 0x8F, 0xA8));

    private static readonly Brush PlanetBody = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(0x10, 0x14, 0x2C), 0.0),
            new GradientStop(Color.FromRgb(0x0A, 0x0D, 0x1E), 0.85),
            new GradientStop(Color.FromRgb(0x14, 0x19, 0x3A), 1.0),
        })
    {
        GradientOrigin = new Point(0.3, 0.25),
    });

    private static readonly Brush Atmosphere = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0, 0x7C, 0x86, 0xFF), 0.90),
            new GradientStop(Color.FromArgb(0x55, 0x8E, 0x97, 0xFF), 0.955),
            new GradientStop(Color.FromArgb(0x30, 0x5C, 0xC8, 0xE8), 0.975),
            new GradientStop(Color.FromArgb(0, 0x5C, 0xC8, 0xE8), 1.0),
        }));

    private static readonly Brush[] StarBrushes =
    {
        Frozen(new SolidColorBrush(Color.FromArgb(45, 205, 212, 235))),
        Frozen(new SolidColorBrush(Color.FromArgb(75, 205, 212, 235))),
        Frozen(new SolidColorBrush(Color.FromArgb(110, 220, 226, 245))),
        Frozen(new SolidColorBrush(Color.FromArgb(150, 240, 243, 252))),
        Frozen(new SolidColorBrush(Color.FromArgb(110, 190, 200, 255))),
        Frozen(new SolidColorBrush(Color.FromArgb(90, 255, 232, 210))),
    };

    private static readonly Star[] Stars = MakeStars(650);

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
        dc.DrawEllipse(IndigoNebula, null, new Point(width * 0.78, height * 0.12), width * 0.55, height * 0.55);
        dc.DrawEllipse(TealNebula, null, new Point(width * 0.08, height * 0.85), width * 0.45, height * 0.5);

        var count = (int)Math.Clamp(width * height / 5200, 100, Stars.Length);
        for (var i = 0; i < count; i++)
        {
            var star = Stars[i];
            dc.DrawEllipse(StarBrushes[star.Brush], null, new Point(star.X * width, star.Y * height), star.Radius, star.Radius);
        }

        // The planet: a big dark disc whose upper left edge shows in the lower right corner, with a thin glow.
        var radius = Math.Max(width, height) * 0.62;
        var center = new Point(width * 1.02, height + radius * 0.62);
        dc.DrawEllipse(Atmosphere, null, center, radius * 1.04, radius * 1.04);
        dc.DrawEllipse(PlanetBody, null, center, radius, radius);
    }

    private static Star[] MakeStars(int count)
    {
        var random = new Random(20251105);
        var stars = new Star[count];
        for (var i = 0; i < count; i++)
        {
            var size = random.NextDouble();
            var radius = size < 0.85 ? 0.45 + size * 0.45 : 0.9 + (size - 0.85) * 4;
            stars[i] = new Star(random.NextDouble(), random.NextDouble(), radius, random.Next(StarBrushes.Length));
        }

        return stars;
    }

    private static Brush Nebula(Color color) =>
        Frozen(new RadialGradientBrush(color, Color.FromArgb(0, color.R, color.G, color.B)));

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
