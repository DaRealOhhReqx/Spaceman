using System.Windows;
using System.Windows.Media;

namespace Spaceman.Wpf.Controls;

/// <summary>
/// The window background, the full show: indigo-black space with three nebula clouds, a distant spiral galaxy, a
/// glowing moon with craters in the upper right (it shines through the glass header), the limb of a planet with a
/// blue atmosphere in the lower right and a dense field of stars. On a small extra layer: twinkling stars, shooting
/// stars, drifting moon dust and a satellite with a blinking light. The big background is drawn once; only the small
/// layer is redrawn (24 frames per second, nothing while minimized or when Windows' animations are off).
/// </summary>
public sealed class StarField : FrameworkElement
{
    private static readonly Brush Sky = Frozen(new LinearGradientBrush(
        Color.FromRgb(0x0C, 0x0F, 0x26), Color.FromRgb(0x04, 0x05, 0x0E), 90));

    private static readonly Brush IndigoNebula = Nebula(Color.FromArgb(0x48, 0x56, 0x4C, 0xE0));
    private static readonly Brush MagentaNebula = Nebula(Color.FromArgb(0x2C, 0xB0, 0x44, 0xC8));
    private static readonly Brush TealNebula = Nebula(Color.FromArgb(0x30, 0x22, 0xA0, 0xC0));
    private static readonly Brush GalaxyCore = Nebula(Color.FromArgb(0x90, 0xF0, 0xE6, 0xFF));
    private static readonly Brush GalaxyArms = Nebula(Color.FromArgb(0x40, 0x9A, 0x8C, 0xFF));

    private static readonly Brush PlanetBody = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(0x16, 0x1B, 0x3C), 0.0),
            new GradientStop(Color.FromRgb(0x0A, 0x0D, 0x22), 0.85),
            new GradientStop(Color.FromRgb(0x24, 0x2C, 0x66), 1.0),
        })
    {
        GradientOrigin = new Point(0.3, 0.25),
    });

    private static readonly Brush Atmosphere = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0, 0x7C, 0x86, 0xFF), 0.88),
            new GradientStop(Color.FromArgb(0x90, 0x9A, 0xA4, 0xFF), 0.955),
            new GradientStop(Color.FromArgb(0x60, 0x4C, 0xD8, 0xF0), 0.975),
            new GradientStop(Color.FromArgb(0, 0x4C, 0xD8, 0xF0), 1.0),
        }));

    private static readonly Brush[] StarBrushes =
    {
        Frozen(new SolidColorBrush(Color.FromArgb(55, 205, 212, 235))),
        Frozen(new SolidColorBrush(Color.FromArgb(90, 205, 212, 235))),
        Frozen(new SolidColorBrush(Color.FromArgb(130, 220, 226, 245))),
        Frozen(new SolidColorBrush(Color.FromArgb(190, 245, 247, 255))),
        Frozen(new SolidColorBrush(Color.FromArgb(150, 180, 195, 255))),
        Frozen(new SolidColorBrush(Color.FromArgb(120, 255, 225, 200))),
    };

    private static readonly Brush StarGlow = Frozen(new RadialGradientBrush(
        Color.FromArgb(110, 190, 200, 255), Color.FromArgb(0, 190, 200, 255)));

    private static readonly Pen StarCross = FrozenPen(Color.FromArgb(170, 235, 240, 255), 0.7);

    private static readonly Star[] Stars = MakeStars(900, 20251105);
    private static readonly Star[] Twinklers = MakeStars(70, 4711);

    private static readonly Crater[] Craters = MakeCraters(30);

    private static readonly Brush MoonHalo = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x70, 0xC8, 0xCE, 0xFF), 0.0),
            new GradientStop(Color.FromArgb(0x30, 0x9A, 0x8C, 0xFF), 0.45),
            new GradientStop(Color.FromArgb(0x00, 0x7C, 0x86, 0xFF), 1.0),
        }));

    private static readonly Brush MoonDisc = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(0xF4, 0xF5, 0xFA), 0.0),
            new GradientStop(Color.FromRgb(0xD0, 0xD4, 0xE2), 0.6),
            new GradientStop(Color.FromRgb(0x9A, 0x9F, 0xBC), 1.0),
        })
    {
        GradientOrigin = new Point(0.35, 0.3),
    });

    private static readonly Brush Mare = Frozen(new RadialGradientBrush(
        Color.FromArgb(0x70, 0x78, 0x7E, 0x96), Color.FromArgb(0x00, 0x78, 0x7E, 0x96)));
    private static readonly Brush CraterFloor = Frozen(new SolidColorBrush(Color.FromArgb(0x60, 0x80, 0x86, 0x9C)));
    private static readonly Brush CraterLight = Frozen(new SolidColorBrush(Color.FromArgb(0x55, 0xFA, 0xFB, 0xFF)));
    private static readonly Pen CraterRim = FrozenPen(Color.FromArgb(0x70, 0xF2, 0xF3, 0xF8), 0.7);
    private static readonly Brush Corona = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x00, 0xC8, 0xCE, 0xFF), 0.55),
            new GradientStop(Color.FromArgb(0x70, 0xC8, 0xCE, 0xFF), 0.62),
            new GradientStop(Color.FromArgb(0x30, 0x8A, 0x7C, 0xFF), 0.75),
            new GradientStop(Color.FromArgb(0x00, 0x4C, 0xD8, 0xF0), 1.0),
        }));
    private static readonly Pen RimLight = FrozenPen(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF), 2.2);

    private static readonly Brush MoonNight = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0xE0, 0x08, 0x0A, 0x1C), 0.0),
            new GradientStop(Color.FromArgb(0xA0, 0x08, 0x0A, 0x1C), 0.78),
            new GradientStop(Color.FromArgb(0x00, 0x08, 0x0A, 0x1C), 1.0),
        }));

    private static readonly Brush DustBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xE4, 0xDE, 0xD2)));
    private static readonly Brush SatelliteBody = Frozen(new SolidColorBrush(Color.FromRgb(0xB8, 0xBE, 0xD4)));
    private static readonly Brush SatellitePanel = Frozen(new SolidColorBrush(Color.FromRgb(0x4A, 0x5C, 0xC8)));
    private static readonly Brush BlinkRed = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x60, 0x70)));
    private static readonly Brush BlinkGlow = Frozen(new RadialGradientBrush(
        Color.FromArgb(0xA0, 0xFF, 0x60, 0x70), Color.FromArgb(0, 0xFF, 0x60, 0x70)));

    private readonly DrawingVisual _motion = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Random _random = new(11);
    private readonly Mote[] _motes = MakeMotes(45);
    private double _lastFrame;
    private double _nextShootingStar = 3;
    private double _shootingStart = -1;
    private Point _shootingFrom;
    private Vector _shootingDirection;
    private bool _subscribed;
    private bool _broken;

    public StarField()
    {
        AddVisualChild(_motion);
        Loaded += (_, _) => Subscribe(true);
        Unloaded += (_, _) => Subscribe(false);
    }

    private readonly record struct Star(double X, double Y, double Radius, int Brush, bool Sparkle);

    private readonly record struct Crater(double X, double Y, double Radius);

    /// <summary>Where the moon is: upper right, so it shows through the glass header.</summary>
    private static (Point Center, double Radius) MoonPlace(double width) => (new Point(width - 140, 64), 80);

    private readonly record struct Mote(double X, double Y, double SpeedX, double SpeedY, double Size, double Alpha, double Phase);

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) =>
        index == 0 ? _motion : throw new ArgumentOutOfRangeException(nameof(index));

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
        dc.DrawEllipse(IndigoNebula, null, new Point(width * 0.74, height * 0.16), width * 0.6, height * 0.6);
        dc.DrawEllipse(MagentaNebula, null, new Point(width * 0.42, height * 0.62), width * 0.38, height * 0.32);
        dc.DrawEllipse(TealNebula, null, new Point(width * 0.06, height * 0.88), width * 0.48, height * 0.55);
        DrawGalaxy(dc, new Point(width * 0.2, height * 0.3), Math.Min(width, height) * 0.09);

        var count = (int)Math.Clamp(width * height / 3000, 150, Stars.Length);
        for (var i = 0; i < count; i++)
        {
            var star = Stars[i];
            var at = new Point(star.X * width, star.Y * height);
            if (star.Sparkle)
            {
                var reach = star.Radius * 5;
                dc.DrawEllipse(StarGlow, null, at, reach, reach);
                dc.DrawLine(StarCross, new Point(at.X - reach, at.Y), new Point(at.X + reach, at.Y));
                dc.DrawLine(StarCross, new Point(at.X, at.Y - reach), new Point(at.X, at.Y + reach));
            }

            dc.DrawEllipse(StarBrushes[star.Brush], null, at, star.Radius, star.Radius);
        }

        var (moonCenter, moonRadius) = MoonPlace(width);
        DrawMoon(dc, moonCenter, moonRadius);

        var radius = Math.Max(width, height) * 0.62;
        var center = new Point(width * 1.02, height + radius * 0.62);
        dc.DrawEllipse(Atmosphere, null, center, radius * 1.05, radius * 1.05);
        dc.DrawEllipse(PlanetBody, null, center, radius, radius);
    }

    /// <summary>A small, slanted spiral galaxy far away: bright core, soft arms.</summary>
    private static void DrawGalaxy(DrawingContext dc, Point center, double size)
    {
        dc.PushTransform(new RotateTransform(-28, center.X, center.Y));
        dc.DrawEllipse(GalaxyArms, null, center, size * 1.6, size * 0.45);
        dc.DrawEllipse(GalaxyArms, null, center, size * 0.9, size * 0.3);
        dc.DrawEllipse(GalaxyCore, null, center, size * 0.28, size * 0.14);
        dc.Pop();
    }

    /// <summary>
    /// The moon: wide glow, a bright disc with soft maria, many craters lit from the upper right, a bright rim on the
    /// lit edge and a narrow, soft night side on the lower left.
    /// </summary>
    private static void DrawMoon(DrawingContext dc, Point center, double radius)
    {
        dc.DrawEllipse(MoonHalo, null, center, radius * 2.3, radius * 2.3);
        dc.PushClip(new EllipseGeometry(center, radius, radius));
        dc.DrawEllipse(MoonDisc, null, center, radius, radius);
        foreach (var (mx, my, mr) in new[] { (-0.3, -0.15, 0.5), (0.15, 0.35, 0.38), (0.35, -0.35, 0.28), (-0.45, 0.4, 0.25) })
        {
            dc.DrawEllipse(Mare, null, new Point(center.X + mx * radius, center.Y + my * radius), mr * radius, mr * radius * 0.8);
        }

        foreach (var crater in Craters)
        {
            var at = new Point(center.X + crater.X * radius, center.Y + crater.Y * radius);
            var r = crater.Radius * radius;
            dc.DrawEllipse(CraterFloor, null, at, r, r);
            dc.DrawEllipse(CraterLight, null, new Point(at.X - r * 0.25, at.Y + r * 0.25), r * 0.6, r * 0.6);
            dc.DrawEllipse(null, CraterRim, new Point(at.X + r * 0.1, at.Y - r * 0.1), r, r);
        }

        dc.DrawEllipse(MoonNight, null, new Point(center.X - radius * 1.3, center.Y + radius * 0.85), radius * 1.3, radius * 1.3);
        dc.Pop();

        // bright rim on the lit (upper right) edge
        var rim = new StreamGeometry();
        using (var g = rim.Open())
        {
            g.BeginFigure(new Point(center.X - radius * 0.2, center.Y - radius * 0.98), false, false);
            g.ArcTo(new Point(center.X + radius * 0.85, center.Y + radius * 0.52), new Size(radius - 1, radius - 1), 0, false,
                SweepDirection.Clockwise, true, true);
        }

        rim.Freeze();
        dc.DrawGeometry(null, RimLight, rim);
    }

    private static Crater[] MakeCraters(int count)
    {
        var random = new Random(1969);
        var craters = new List<Crater>();
        while (craters.Count < count)
        {
            var x = random.NextDouble() * 2 - 1;
            var y = random.NextDouble() * 2 - 1;
            var r = 0.03 + Math.Pow(random.NextDouble(), 2.2) * 0.13;
            if (Math.Sqrt(x * x + y * y) + r < 0.97)
            {
                craters.Add(new Crater(x, y, r));
            }
        }

        return craters.ToArray();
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

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (_broken || now - _lastFrame < 1.0 / 24 || !IsVisible
            || Application.Current?.MainWindow is { WindowState: WindowState.Minimized })
        {
            return;
        }

        _lastFrame = now;
        try
        {
            double width = ActualWidth;
            double height = ActualHeight;
            using var dc = _motion.RenderOpen();
            if (width < 1 || height < 1 || !SystemParameters.ClientAreaAnimation)
            {
                return;
            }

            foreach (var star in Twinklers)
            {
                // Each star breathes at its own pace: X doubles as phase, Radius as speed.
                var glow = 0.5 + 0.5 * Math.Sin(now * (0.7 + star.Radius) + star.X * 40);
                var size = 0.6 + 1.9 * glow * glow;
                var at = new Point(star.X * width, star.Y * height);
                dc.PushOpacity(0.1 + 0.9 * glow);
                if (star.Sparkle)
                {
                    dc.DrawEllipse(StarGlow, null, at, size * 4, size * 4);
                }

                dc.DrawEllipse(StarBrushes[star.Brush], null, at, size, size);
                dc.Pop();
            }

            DrawMoonLife(dc, now, width);
            DrawMoonDust(dc, now, width, height);
            DrawSatellite(dc, now, width, height);
            DrawShootingStar(dc, now, width, height);
        }
        catch (Exception)
        {
            _broken = true;
            Subscribe(false);
        }
    }

    private void DrawMoonDust(DrawingContext dc, double now, double width, double height)
    {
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

            dc.PushOpacity(mote.Alpha * (0.7 + 0.3 * Math.Sin(now * 0.8 + mote.Phase)));
            dc.DrawEllipse(DustBrush, null, new Point(x, y), mote.Size, mote.Size);
            dc.Pop();
        }
    }

    /// <summary>The moon's corona breathes, and a little probe circles it (hidden while behind the moon).</summary>
    private static void DrawMoonLife(DrawingContext dc, double now, double width)
    {
        var (center, radius) = MoonPlace(width);
        dc.PushOpacity(0.45 + 0.35 * Math.Sin(now * 0.9));
        dc.DrawEllipse(Corona, null, center, radius * 1.65, radius * 1.65);
        dc.Pop();

        var angle = now * 0.45;
        var local = new Point(Math.Cos(angle) * radius * 1.45, Math.Sin(angle) * radius * 0.32);
        var tilt = -14 * Math.PI / 180;
        var at = new Point(
            center.X + local.X * Math.Cos(tilt) - local.Y * Math.Sin(tilt),
            center.Y + local.X * Math.Sin(tilt) + local.Y * Math.Cos(tilt));
        var behind = Math.Sin(angle) < 0 && (at - center).Length < radius;
        if (behind)
        {
            return;
        }

        dc.DrawRectangle(SatellitePanel, null, new Rect(at.X - 7, at.Y - 1.1, 4.5, 2.2));
        dc.DrawRectangle(SatellitePanel, null, new Rect(at.X + 2.5, at.Y - 1.1, 4.5, 2.2));
        dc.DrawRectangle(SatelliteBody, null, new Rect(at.X - 2, at.Y - 1.6, 4, 3.2));
        if (now % 1.1 < 0.2)
        {
            dc.DrawEllipse(BlinkGlow, null, new Point(at.X, at.Y - 2.2), 4.5, 4.5);
            dc.DrawEllipse(BlinkRed, null, new Point(at.X, at.Y - 2.2), 1, 1);
        }
    }

    /// <summary>A satellite crossing the upper sky every minute or so, its red light blinking.</summary>
    private static void DrawSatellite(DrawingContext dc, double now, double width, double height)
    {
        const double period = 70;
        var t = now % period / 38; // visible for 38 of 70 seconds
        if (t > 1)
        {
            return;
        }

        var at = new Point(-30 + (width + 60) * t, height * 0.2 + height * 0.06 * Math.Sin(t * Math.PI));
        dc.PushTransform(new RotateTransform(12, at.X, at.Y));
        dc.DrawRectangle(SatellitePanel, null, new Rect(at.X - 11, at.Y - 1.6, 7, 3.2));
        dc.DrawRectangle(SatellitePanel, null, new Rect(at.X + 4, at.Y - 1.6, 7, 3.2));
        dc.DrawRectangle(SatelliteBody, null, new Rect(at.X - 3, at.Y - 2.2, 6, 4.4));
        dc.Pop();
        if (now % 1.4 < 0.25)
        {
            dc.DrawEllipse(BlinkGlow, null, new Point(at.X, at.Y - 3), 6, 6);
            dc.DrawEllipse(BlinkRed, null, new Point(at.X, at.Y - 3), 1.3, 1.3);
        }
    }

    private void DrawShootingStar(DrawingContext dc, double now, double width, double height)
    {
        if (_shootingStart < 0 && now >= _nextShootingStar)
        {
            _shootingStart = now;
            _shootingFrom = new Point(width * (0.15 + 0.7 * _random.NextDouble()), height * 0.45 * _random.NextDouble());
            var angle = (_random.NextDouble() < 0.5 ? 150 : 30) + (_random.NextDouble() - 0.5) * 20;
            var rad = angle * Math.PI / 180;
            _shootingDirection = new Vector(Math.Cos(rad), Math.Sin(rad));
        }

        if (_shootingStart < 0)
        {
            return;
        }

        const double duration = 0.9;
        var t = (now - _shootingStart) / duration;
        if (t >= 1)
        {
            _shootingStart = -1;
            _nextShootingStar = now + 5 + _random.NextDouble() * 7;
            return;
        }

        var travel = Math.Max(width, height) * 0.45;
        var head = _shootingFrom + _shootingDirection * travel * t;
        var tail = head - _shootingDirection * 150 * Math.Sin(Math.PI * Math.Min(1, t * 1.4));
        var fade = Math.Sin(Math.PI * t);
        var brush = new LinearGradientBrush(
            Color.FromArgb(0, 200, 210, 255), Color.FromArgb((byte)(240 * fade), 235, 242, 255), 0)
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = tail,
            EndPoint = head,
        };
        dc.DrawLine(new Pen(brush, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tail, head);
        dc.DrawEllipse(StarGlow, null, head, 7 * fade + 1, 7 * fade + 1);
        dc.DrawEllipse(StarBrushes[3], null, head, 1.9 * fade + 0.4, 1.9 * fade + 0.4);
    }

    private static Star[] MakeStars(int count, int seed)
    {
        var random = new Random(seed);
        var stars = new Star[count];
        for (var i = 0; i < count; i++)
        {
            var size = random.NextDouble();
            var radius = size < 0.8 ? 0.45 + size * 0.5 : size < 0.97 ? 0.9 + (size - 0.8) * 4 : 1.6 + (size - 0.97) * 25;
            stars[i] = new Star(random.NextDouble(), random.NextDouble(), radius, random.Next(StarBrushes.Length), size > 0.985);
        }

        return stars;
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
                (random.NextDouble() - 0.5) * 9,
                -(1.5 + random.NextDouble() * 6),
                0.6 + random.NextDouble() * 1.3,
                0.15 + random.NextDouble() * 0.35,
                random.NextDouble() * Math.PI * 2);
        }

        return motes;
    }

    private static Brush Nebula(Color color) =>
        Frozen(new RadialGradientBrush(color, Color.FromArgb(0, color.R, color.G, color.B)));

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
