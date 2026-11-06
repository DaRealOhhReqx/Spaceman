using System.Windows;
using System.Windows.Media;

namespace Spaceman.Wpf.Controls;

/// <summary>
/// The window background: a deep-space gradient, soft nebulae and a field of stars (always the same ones, so the
/// sky does not jump when the window is resized). Some stars twinkle and now and then a shooting star crosses the
/// sky; both are drawn on a small extra layer, so the big background is never redrawn for them. Windows'
/// "show animations" setting turns the movement off.
/// </summary>
public sealed class StarField : FrameworkElement
{
    private const int TwinkleCount = 46;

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
    private static readonly Star[] Twinklers = MakeTwinklers(TwinkleCount);

    private readonly DrawingVisual _motion = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Random _random = new(11);
    private bool _broken; // decoration: after an error the sky just stops moving
    private double _lastFrame;
    private double _nextShootingStar = 4;
    private double _shootingStart = -1;
    private Point _shootingFrom;
    private Vector _shootingDirection;
    private bool _subscribed;

    public StarField()
    {
        AddVisualChild(_motion);
        Loaded += (_, _) => Subscribe(true);
        Unloaded += (_, _) => Subscribe(false);
    }

    private readonly record struct Star(double X, double Y, double Radius, int Brush, bool Sparkle);

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) =>
        index == 0 ? _motion : throw new ArgumentOutOfRangeException(nameof(index));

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
            return; // 24 frames per second are plenty for twinkling; nothing while the window is minimized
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
                var glow = 0.5 + 0.5 * Math.Sin(now * (0.6 + star.Radius) + star.X * 40);
                var size = 0.6 + 1.6 * glow * glow;
                dc.PushOpacity(0.15 + 0.85 * glow);
                dc.DrawEllipse(StarBrushes[star.Brush], null, new Point(star.X * width, star.Y * height), size, size);
                dc.Pop();
            }

            DrawShootingStar(dc, now, width, height);
        }
        catch (Exception)
        {
            _broken = true;
            Subscribe(false);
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
            _nextShootingStar = now + 7 + _random.NextDouble() * 9;
            return;
        }

        var travel = Math.Max(width, height) * 0.45;
        var head = _shootingFrom + _shootingDirection * travel * t;
        var tail = head - _shootingDirection * 120 * Math.Sin(Math.PI * Math.Min(1, t * 1.4));
        var fade = Math.Sin(Math.PI * t);
        var brush = new LinearGradientBrush(
            Color.FromArgb(0, 255, 255, 255), Color.FromArgb((byte)(230 * fade), 230, 240, 255), 0)
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = tail,
            EndPoint = head,
        };
        dc.DrawLine(new Pen(brush, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tail, head);
        dc.DrawEllipse(StarBrushes[4], null, head, 1.8 * fade + 0.4, 1.8 * fade + 0.4);
    }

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

    private static Star[] MakeTwinklers(int count)
    {
        var random = new Random(4711);
        var stars = new Star[count];
        for (var i = 0; i < count; i++)
        {
            stars[i] = new Star(random.NextDouble(), random.NextDouble(), random.NextDouble() * 1.4, random.Next(StarBrushes.Length), false);
        }

        return stars;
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
