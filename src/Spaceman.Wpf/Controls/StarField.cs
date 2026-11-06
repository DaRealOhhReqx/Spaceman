using System.Windows;
using System.Windows.Media;

namespace Spaceman.Wpf.Controls;

/// <summary>
/// The window background: indigo-black space with two soft nebula clouds, the moon in the upper right (it shows
/// through the glass header), the dark limb of a planet in the lower right and a fine field of stars (always the same
/// ones, so the sky does not jump when the window is resized). Only a little moon dust drifts slowly, on its own small
/// layer; Windows' "show animations" setting stops it.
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
    private static readonly Crater[] Craters =
    {
        new(-0.38, -0.30, 0.16), new(0.22, -0.45, 0.10), new(0.30, 0.10, 0.20), new(-0.10, 0.42, 0.12),
        new(-0.50, 0.15, 0.08), new(0.05, -0.05, 0.07), new(0.55, -0.15, 0.06), new(-0.22, -0.62, 0.05),
        new(0.42, 0.48, 0.07), new(-0.62, -0.08, 0.05),
    };

    private static readonly Brush MoonHalo = Frozen(new RadialGradientBrush(
        Color.FromArgb(0x30, 0xB8, 0xBE, 0xFF), Color.FromArgb(0, 0xB8, 0xBE, 0xFF)));

    private static readonly Brush MoonDisc = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(0xEC, 0xEE, 0xF4), 0.0),
            new GradientStop(Color.FromRgb(0xC9, 0xCD, 0xD9), 0.6),
            new GradientStop(Color.FromRgb(0x9A, 0x9F, 0xB2), 1.0),
        })
    {
        GradientOrigin = new Point(0.35, 0.3),
    });

    private static readonly Brush Mare = Frozen(new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x86, 0x9C)));
    private static readonly Brush CraterFloor = Frozen(new SolidColorBrush(Color.FromArgb(0x70, 0x92, 0x97, 0xAA)));
    private static readonly Pen CraterRim = FrozenPen(Color.FromArgb(0x80, 0xF2, 0xF3, 0xF8), 0.9);

    private static readonly Brush MoonNight = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0xF2, 0x07, 0x0A, 0x14), 0.0),
            new GradientStop(Color.FromArgb(0xD8, 0x07, 0x0A, 0x14), 0.7),
            new GradientStop(Color.FromArgb(0x00, 0x07, 0x0A, 0x14), 1.0),
        }));

    private static readonly Brush DustBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xDE, 0xD8, 0xCB)));

    private readonly DrawingVisual _dust = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Mote[] _motes = MakeMotes(38);
    private double _lastFrame;
    private bool _subscribed;
    private bool _broken;

    public StarField()
    {
        AddVisualChild(_dust);
        Loaded += (_, _) => Subscribe(true);
        Unloaded += (_, _) => Subscribe(false);
    }

    private readonly record struct Crater(double X, double Y, double Radius);

    private readonly record struct Mote(double X, double Y, double SpeedX, double SpeedY, double Size, double Alpha, double Phase);

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) =>
        index == 0 ? _dust : throw new ArgumentOutOfRangeException(nameof(index));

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

        DrawMoon(dc, new Point(width - 150, 62), 104);

        // The planet: a big dark disc whose upper left edge shows in the lower right corner, with a thin glow.
        var radius = Math.Max(width, height) * 0.62;
        var center = new Point(width * 1.02, height + radius * 0.62);
        dc.DrawEllipse(Atmosphere, null, center, radius * 1.04, radius * 1.04);
        dc.DrawEllipse(PlanetBody, null, center, radius, radius);
    }

    /// <summary>The moon: soft halo, grey disc with maria and craters, the night side on the lower left.</summary>
    private static void DrawMoon(DrawingContext dc, Point center, double radius)
    {
        dc.DrawEllipse(MoonHalo, null, center, radius * 1.6, radius * 1.6);
        dc.PushClip(new EllipseGeometry(center, radius, radius));
        dc.DrawEllipse(MoonDisc, null, center, radius, radius);
        dc.DrawEllipse(Mare, null, new Point(center.X - radius * 0.25, center.Y - radius * 0.1), radius * 0.42, radius * 0.3);
        dc.DrawEllipse(Mare, null, new Point(center.X + radius * 0.2, center.Y + radius * 0.3), radius * 0.3, radius * 0.22);
        foreach (var crater in Craters)
        {
            var at = new Point(center.X + crater.X * radius, center.Y + crater.Y * radius);
            var r = crater.Radius * radius;
            dc.DrawEllipse(CraterFloor, null, at, r, r);
            dc.DrawEllipse(null, CraterRim, new Point(at.X + r * 0.12, at.Y + r * 0.12), r, r);
        }

        // night side: a dark disc slightly offset, so a bright crescent-gibbous moon remains
        dc.DrawEllipse(MoonNight, null, new Point(center.X - radius * 0.95, center.Y + radius * 0.55), radius * 1.35, radius * 1.35);
        dc.Pop();
    }

    private void Subscribe(bool on)
    {
        if (on && !_subscribed)
        {
            CompositionTarget.Rendering += OnFrame;
            _subscribed = true;
        }
        else if (!on && _subscribed)
        {
            CompositionTarget.Rendering -= OnFrame;
            _subscribed = false;
        }
    }

    /// <summary>A little moon dust drifting through the window, 20 frames per second, very faint.</summary>
    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (_broken || now - _lastFrame < 1.0 / 20 || !IsVisible
            || Application.Current?.MainWindow is { WindowState: WindowState.Minimized })
        {
            return;
        }

        _lastFrame = now;
        try
        {
            double width = ActualWidth;
            double height = ActualHeight;
            using var dc = _dust.RenderOpen();
            if (width < 1 || height < 1 || !SystemParameters.ClientAreaAnimation)
            {
                return;
            }

            foreach (var mote in _motes)
            {
                var x = (mote.X * width + mote.SpeedX * now) % width;
                var y = (mote.Y * height + mote.SpeedY * now) % height;
                if (x < 0)
                {
                    x += width;
                }

                if (y < 0)
                {
                    y += height;
                }

                var flicker = 0.75 + 0.25 * Math.Sin(now * 0.8 + mote.Phase);
                dc.PushOpacity(mote.Alpha * flicker);
                dc.DrawEllipse(DustBrush, null, new Point(x, y), mote.Size, mote.Size);
                dc.Pop();
            }
        }
        catch (Exception)
        {
            _broken = true;
            Subscribe(false);
        }
    }

    private static Mote[] MakeMotes(int count)
    {
        var random = new Random(4242);
        var motes = new Mote[count];
        for (var i = 0; i < count; i++)
        {
            motes[i] = new Mote(
                random.NextDouble(),
                random.NextDouble(),
                (random.NextDouble() - 0.5) * 8,
                -(1.5 + random.NextDouble() * 5),
                0.6 + random.NextDouble() * 1.1,
                0.12 + random.NextDouble() * 0.28,
                random.NextDouble() * Math.PI * 2);
        }

        return motes;
    }

    private static Pen FrozenPen(Color color, double thickness)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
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
