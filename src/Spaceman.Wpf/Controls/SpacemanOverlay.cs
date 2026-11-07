using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Spaceman.Core.Util;
using Spaceman.Wpf.Localization;

namespace Spaceman.Wpf.Controls;

/// <summary>
/// The little spaceman on top of the treemap. He floats in a corner (and moves out of the way of the mouse),
/// flies over the map with his radar while a scan runs, and sweeps deleted files off the map with his broom.
/// Clicks go through him to the treemap.
/// </summary>
public sealed class SpacemanOverlay : FrameworkElement
{
    public static readonly DependencyProperty IsScanningProperty = DependencyProperty.Register(
        nameof(IsScanning), typeof(bool), typeof(SpacemanOverlay),
        new FrameworkPropertyMetadata(false, (d, _) => ((SpacemanOverlay)d).InvalidateVisual()));

    public static readonly DependencyProperty HasMapProperty = DependencyProperty.Register(
        nameof(HasMap), typeof(bool), typeof(SpacemanOverlay),
        new FrameworkPropertyMetadata(false, (d, _) => ((SpacemanOverlay)d).InvalidateVisual()));

    public static readonly DependencyProperty ScanTextProperty = DependencyProperty.Register(
        nameof(ScanText), typeof(string), typeof(SpacemanOverlay),
        new FrameworkPropertyMetadata(string.Empty));

    // How many deleted files are swept one by one; smaller and further ones vanish together at the end.
    private const int MaxIndividualSweeps = 5;

    // Points of the figure in its own coordinates (a comic astronaut about 108 units tall: helmet top -57, soles +50;
    // looking left, origin in the belly). The broom turns around Pivot, the hands hold it, elbows and knees bend.
    private static readonly Point BroomTop = new(14, -26);
    private static readonly Point BroomJoin = new(-30, 18);
    private static readonly Point BroomTip = BroomPoint(23.5, 0);
    private static readonly Point Pivot = new(-5, -7);
    private static readonly Point BackHand = new(2, -14);
    private static readonly Point FrontHand = new(-12, 0);
    private static readonly Point BackShoulder = new(11, -21);
    private static readonly Point FrontShoulder = new(-13, -21);
    private static readonly Point BackHip = new(8, 13);
    private static readonly Point FrontHip = new(-6, 13);
    private static readonly Point BackFoot = new(14, 43);
    private static readonly Point FrontFoot = new(-12, 43);
    private static readonly Point HelmetCenter = new(-1, -42);
    private static readonly Point VisorCenter = new(-6, -41);
    private const double Limb = 11;    // upper and lower arm
    private const double Shank = 15;   // thigh and shin

    // Comic inking: black outlines, solid black shadows, halftone dots for the half shadows, a soft gradient underneath.
    private static readonly Color Ink = Rgb(0x0B0B12);
    private static readonly Pen Outline = RoundPen(Ink, 1.8);
    private static readonly Pen HeavyOutline = RoundPen(Ink, 2.2);
    private static readonly Pen ThinOutline = RoundPen(Ink, 1.2);
    private static readonly Pen FinePen = RoundPen(Ink, 0.75);
    private static readonly Brush SpotBlack = Solid(Ink);
    private static readonly Brush ShadowBrush = Solid(Argb(0x78000008));
    private static readonly Brush SuitBrush = Linear(new Point(0.15, 0), new Point(0.85, 1), (0, Rgb(0xFBF9F4)), (0.6, Rgb(0xE9E5DC)), (1, Rgb(0xCBC6BB)));
    private static readonly Brush SuitDots = Dots(Rgb(0xEEEBE3), Rgb(0x8E8A84), 2.4, 0.62);
    private static readonly Brush FarDots = Dots(Rgb(0xC9C6BE), Rgb(0x8E8A84), 2.2, 0.7);
    private static readonly Brush PackBrush = Linear(new Point(0, 0), new Point(1, 1), (0, Rgb(0xEDEAE2)), (1, Rgb(0xBDB8AD)));
    private static readonly Brush PackDots = Dots(Rgb(0xE2DFD6), Rgb(0x9C988F), 2.4, 0.62);
    private static readonly Brush GreyBrush = Solid(Rgb(0xB9B6AD));
    private static readonly Brush KnobBrush = Solid(Rgb(0x3A3D48));
    private static readonly Brush BootBrush = Solid(Rgb(0x6A6F80));
    private static readonly Brush FarBootBrush = Solid(Rgb(0x4A4E5C));
    private static readonly Brush ModuleBrush = Solid(Rgb(0xC9CBD2));
    private static readonly Brush ScreenBrush = Solid(Rgb(0x1E2A3A));
    private static readonly Brush RedKnob = Solid(Rgb(0xD8452E));
    private static readonly Brush PatchBlue = Solid(Rgb(0x2850A8));
    private static readonly Brush White = Solid(Rgb(0xFFFFFF));
    private static readonly Brush NeckBrush = Solid(Rgb(0xA9A6A0));
    private static readonly Brush HelmetBrush = Linear(new Point(0.1, 0.05), new Point(0.9, 1), (0, Rgb(0xFFFFFF)), (0.55, Rgb(0xEDEBE5)), (1, Rgb(0xBFBBB2)));
    private static readonly Brush HelmetDots = Dots(Rgb(0xF4F2EC), Rgb(0x8E8A84), 2.4, 0.62);
    private static readonly Brush LampLight = Solid(Rgb(0xFFF6D8));
    private static readonly Brush LampGlow = Frozen(new RadialGradientBrush(Argb(0x90FFF2C0), Argb(0x00FFF2C0)));
    private static readonly Brush VisorBrush = Linear(new Point(0.25, 0), new Point(0.6, 1), (0, Rgb(0xF8DE8E)), (0.4, Rgb(0xC88B2A)), (1, Rgb(0x2E1A06)));
    private static readonly Brush VisorDots = Dots(Rgb(0x6A4512), Rgb(0x2E1A06), 2.0, 0.7);
    private static readonly Brush MoonGlint = Solid(Rgb(0xF7F4E8));
    private static readonly Brush Glare = Solid(Argb(0xE6FFFFFF));
    private static readonly Brush SoftGlare = Solid(Argb(0xC8FFFFFF));
    private static readonly Brush StrawBrush = Solid(Rgb(0xE8C46A));
    private static readonly Brush StrawDots = Dots(Rgb(0xE8C46A), Rgb(0x9A6B1E), 2.0, 0.7);
    private static readonly Brush BandBrush = Solid(Rgb(0x8E2A22));
    private static readonly Brush BackGloveBrush = Linear(new Point(0.2, 0), new Point(0.8, 1), (0, Rgb(0xC8CBD5)), (1, Rgb(0x858A98)));
    private static readonly Brush GloveBrush = Linear(new Point(0.2, 0), new Point(0.8, 1), (0, Rgb(0xD3D6DF)), (1, Rgb(0x8E93A2)));
    private static readonly Brush WristBrush = Solid(Rgb(0x8A8F9E));
    private static readonly Brush FlameOuter = Solid(Rgb(0xFF9F43));
    private static readonly Brush FlameInner = Solid(Rgb(0xFFE27A));
    private static readonly Brush ComicYellow = Solid(Rgb(0xFFD60A));
    private static readonly Brush ComicGrey = Solid(Rgb(0x3A3D48));

    private static readonly Pen StripePen = Frozen(new Pen(Solid(Rgb(0xC8202E)), 2.4));
    private static readonly Pen BootShine = RoundPen(Argb(0xA0FFFFFF), 1.0);
    private static readonly Pen ScreenLine = RoundPen(Rgb(0x6BE38A), 0.9);
    private static readonly Pen HorizonPen = RoundPen(Argb(0xC89FD3FF), 0.9);
    private static readonly Pen RimPen = RoundPen(Argb(0xDC7FB8FF), 1.1);
    private static readonly Pen HandleOutline = RoundPen(Ink, 6.2);
    private static readonly Pen HandlePen = RoundPen(Rgb(0xA8713A), 3.6);
    private static readonly Pen GrainPen = RoundPen(Rgb(0xD6A066), 0.8);
    private static readonly Pen ComicTextOutline = Frozen(new Pen(Solid(Ink), 4) { LineJoin = PenLineJoin.Round });
    private static readonly Pen BubblePen = RoundPen(Ink, 2.4);
    private static readonly Typeface ComicFont = new(new FontFamily("Segoe UI Black, Arial Black, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
    private static readonly Dictionary<(Brush, double), Pen> LimbPens = new();

    private static readonly Geometry Pack = FrozenGeometry(new RectangleGeometry(new Rect(10, -33, 21, 43), 5, 5));
    private static readonly Geometry PackSide = FrozenGeometry(new RectangleGeometry(new Rect(21, -33, 10, 43), 4, 4));
    private static readonly Geometry PackEdge = FrozenGeometry(new RectangleGeometry(new Rect(27.5, -33, 3.5, 43), 2, 2));
    private static readonly Geometry Brief = FrozenGeometry(new RectangleGeometry(new Rect(-11, 2, 24, 14), 5, 5));
    private static readonly Geometry BriefSide = FrozenGeometry(new RectangleGeometry(new Rect(4, 2, 9, 14), 4, 4));
    private static readonly Geometry Torso = FrozenGeometry(Curve(new Point(-15, -20), true,
        (new Point(-15, -28), new Point(-6, -28)), (null, new Point(8, -28)), (new Point(16, -28), new Point(16, -19)),
        (null, new Point(15, 0)), (new Point(14, 5), new Point(8, 5)), (null, new Point(-8, 5)), (new Point(-14, 5), new Point(-14, 0))));
    private static readonly Geometry TorsoShade = FrozenGeometry(Curve(new Point(6, -28), true,
        (null, new Point(8, -28)), (new Point(16, -28), new Point(16, -19)), (null, new Point(15, 0)), (new Point(14, 5), new Point(8, 5)),
        (null, new Point(5, 5)), (null, new Point(8, -10))));
    private static readonly Geometry TorsoEdge = FrozenGeometry(Polygon(
        new Point(13, -27), new Point(16, -19), new Point(15, 0), new Point(14, 3.5), new Point(12.6, 0), new Point(13.6, -19)));
    private static readonly Geometry Helmet = FrozenGeometry(new EllipseGeometry(HelmetCenter, 16, 15.5));
    private static readonly Geometry HelmetHalfShadow = Crescent(HelmetCenter, 16, 15.5, new Vector(-7, -4));
    private static readonly Geometry HelmetShadow = Crescent(HelmetCenter, 16, 15.5, new Vector(-2.6, -1.5));
    private static readonly Geometry Visor = FrozenGeometry(new EllipseGeometry(VisorCenter, 11.5, 10.5));
    private static readonly Geometry VisorShade = FrozenGeometry(Polygon(ArcPoints(VisorCenter, 11.5, 10.5, 10, 170, 18)));
    private static readonly Geometry Horizon = FrozenGeometry(Polyline(ArcPoints(new Point(-6, -35.5), 11, 3.8, 195, 345, 14)));
    private static readonly Geometry HelmetRim = FrozenGeometry(Polyline(ArcPoints(HelmetCenter, 17.2, 16.7, 145, 225, 14)));
    private static readonly Geometry GlareA = FrozenGeometry(Polygon(new Point(-14, -47), new Point(-11, -49.5), new Point(-15.5, -38), new Point(-17, -40)));
    private static readonly Geometry GlareB = FrozenGeometry(Polygon(new Point(-9.5, -50), new Point(-8, -50.5), new Point(-12.5, -38.5), new Point(-13.6, -39.4)));
    private static readonly Geometry Boot = FrozenGeometry(Curve(new Point(-9, 4), true,
        (null, new Point(-9, -1)), (new Point(-8, -6), new Point(-2, -6)), (null, new Point(6, -6)), (null, new Point(8, 0)), (null, new Point(8, 4))));
    private static readonly Geometry BroomHead = FrozenGeometry(Curve(BroomPoint(4, -6), true,
        (BroomPoint(12, -10), BroomPoint(22, -12.5)), (null, BroomPoint(23.5, -6)), (null, BroomPoint(22.5, -1)), (null, BroomPoint(24, 3)),
        (null, BroomPoint(22.5, 8)), (null, BroomPoint(22, 12.5)), (BroomPoint(12, 10), BroomPoint(4, 6))));
    private static readonly Geometry BroomShade = FrozenGeometry(Polygon(BroomPoint(12, 3), BroomPoint(22, 8), BroomPoint(22, 12.5), BroomPoint(12, 9)));
    private static readonly Geometry BroomBand = FrozenGeometry(Polygon(
        BroomPoint(-0.5, -4.8), BroomPoint(-0.5, 4.8), BroomPoint(4.5, 6.4), BroomPoint(4.5, -6.4)));

    private static readonly Brush GroundBrush = Gradient(Color.FromRgb(0x9C, 0xA1, 0xB4), Color.FromRgb(0x4E, 0x53, 0x6A), false);
    private static readonly Brush GroundGlow = Solid(Color.FromArgb(0x22, 0xB8, 0xBE, 0xFF));
    private static readonly Pen GroundEdge = FrozenPen(Color.FromArgb(0x90, 0xD8, 0xDC, 0xEA), 1);
    private static readonly Brush GroundCrater = Solid(Color.FromArgb(0x80, 0x6E, 0x73, 0x88));
    private static readonly Pen GroundCraterRim = FrozenPen(Color.FromArgb(0x70, 0xC8, 0xCC, 0xDA), 0.8);
    private static readonly (double X, double Y, double R)[] GroundCraters =
    {
        (0.18, 0.55, 0.035), (0.33, 0.8, 0.02), (0.68, 0.5, 0.03), (0.84, 0.75, 0.022), (0.5, 0.9, 0.015),
    };

    private static readonly Brush DimBrush = Solid(Color.FromArgb(150, 0x05, 0x07, 0x10));
    private static readonly Brush TitleBrush = Solid(Color.FromRgb(0xE8, 0xEC, 0xFF));
    private static readonly Brush HintBrush = Solid(Color.FromRgb(0x8F, 0x9C, 0xCB));
    private static readonly Brush TextShadow = Solid(Color.FromArgb(200, 0, 0, 0));
    private static readonly Brush DustBrush = Solid(Color.FromRgb(0xD6, 0xD3, 0xCC));
    private static readonly Brush AuraBrush = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x50, 0x4C, 0xD8, 0xF0), 0.0),
            new GradientStop(Color.FromArgb(0x28, 0x8A, 0x7C, 0xFF), 0.55),
            new GradientStop(Color.FromArgb(0x00, 0xD4, 0x6B, 0xF0), 1.0),
        }));

    private static readonly Brush TrailBrush = Solid(Color.FromRgb(0x4C, 0xD8, 0xF0));
    private static readonly Brush SparkBrush = Solid(Color.FromRgb(0xF0, 0xF6, 0xFF));
    private static readonly Pen GhostEdge = FrozenPen(Color.FromArgb(170, 0x8E, 0x97, 0xFF), 1);
    private static readonly Typeface TitleFont = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface TextFont = new("Segoe UI");
    private static readonly Dictionary<Color, Brush> SolidCache = new();

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _random = new(7);
    private readonly List<Particle> _particles = new();
    private readonly List<SweepGhost> _queue = new();
    private readonly List<SweepGhost> _rest = new();

    private bool _broken; // an error in the animation switches it off for good: it is decoration, it must never crash anything
    private double _lastTick;
    private double _time;
    private double _sinceRender;
    private bool _subscribed;

    // The figure: chest position, 1 = looking left (as drawn) / -1 = looking right, lean, broom swing, jet flame.
    private Point _pos = new(double.NaN, double.NaN);
    private double _facing = 1;
    private double _tilt;
    private double _broomAngle;
    private double _flame;
    private bool _leftCorner;
    private double _cornerCooldown;
    private double _nextFidget = 9;
    private double _fidgetTime = -1;

    // Flight from one place to another.
    private bool _flying;
    private Point _flightFrom;
    private Point _flightTo;
    private double _flightTime;
    private double _flightDuration;

    // Sweeping deleted files away.
    private Stage _stage = Stage.None;
    private SweepGhost? _current;
    private double _stageTime;
    private double _stageDuration;
    private Point _sweepFrom;
    private Point _sweepTo;
    private double _tipX = double.NaN;
    private string? _freedText;
    private double _freedAge = -1;
    private Point _freedAt;

    public SpacemanOverlay()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Loaded += (_, _) => Subscribe(true);
        Unloaded += (_, _) => Subscribe(false);
    }

    private enum Stage
    {
        None,
        FlyIn,
        Sweep,
        Poof,
        Return,
    }

    /// <summary>A scan is running: dim the map, fly around with the radar.</summary>
    public bool IsScanning
    {
        get => (bool)GetValue(IsScanningProperty);
        set => SetValue(IsScanningProperty, value);
    }

    /// <summary>The treemap shows something (otherwise the spaceman waits in the middle with a hint).</summary>
    public bool HasMap
    {
        get => (bool)GetValue(HasMapProperty);
        set => SetValue(HasMapProperty, value);
    }

    /// <summary>Progress of the running scan, shown under the spaceman.</summary>
    public string ScanText
    {
        get => (string)GetValue(ScanTextProperty);
        set => SetValue(ScanTextProperty, value);
    }

    /// <summary>True while files are being swept off the map.</summary>
    public bool IsSweeping => _stage != Stage.None;

    /// <summary>Animate even if Windows' "show animations" setting is off (used by the UI test on the build server).</summary>
    public static bool ForceAnimations { get; set; }

    private static bool ReducedMotion => !ForceAnimations && !SystemParameters.ClientAreaAnimation;

    private double FigureScale
    {
        get
        {
            var size = Math.Min(ActualWidth, ActualHeight);
            return Math.Clamp(size / 320, 0.5, 0.95);
        }
    }

    /// <summary>Deleted files: fly to each one and sweep it off the map, then show how much space was freed.</summary>
    public void Sweep(SweepEventArgs e)
    {
        if (_broken)
        {
            return;
        }

        try
        {
            StartSweep(e);
        }
        catch (Exception)
        {
            Disable();
        }
    }

    private void StartSweep(SweepEventArgs e)
    {
        _queue.Clear();
        _rest.Clear();
        _current = null;
        var culture = Loc.Instance.Culture;
        _freedText = string.Format(culture, Loc.T("SweepFreed"), SizeFormatter.Format(e.FreedBytes, culture));
        _freedAge = -1;

        foreach (var ghost in e.Ghosts)
        {
            if (_queue.Count < MaxIndividualSweeps && ghost.Rect.Width >= 10 && ghost.Rect.Height >= 8)
            {
                _queue.Add(ghost);
            }
            else
            {
                _rest.Add(ghost);
            }
        }

        // From right to left: he sweeps leftwards, so that is the shortest way.
        _queue.Sort((a, b) => b.Rect.Right.CompareTo(a.Rect.Right));

        PlaceIfNeeded();
        if (ReducedMotion || ActualWidth < 60 || ActualHeight < 60)
        {
            _queue.Clear();
            _rest.Clear();
            ShowFreed(_pos);
            _stage = Stage.None;
        }
        else
        {
            NextGhost();
        }

        InvalidateVisual();
    }

    /// <summary>Puts the spaceman straight at his resting place (for still pictures, e.g. in tests).</summary>
    public void Settle()
    {
        _flying = false;
        _pos = HasMap ? IdlePosition() : EmptyPosition();
        _broomAngle = -10;
        InvalidateVisual();
    }

    /// <summary>The map changed to another folder: the old places of the deleted files do not fit any more.</summary>
    public void CancelSweep()
    {
        _queue.Clear();
        _rest.Clear();
        _current = null;
        if (_stage != Stage.None)
        {
            _stage = Stage.None;
            _broomAngle = 0;
            FlyTo(IdlePosition(), 0.6);
        }
    }

    private void Subscribe(bool on)
    {
        if (on && !_subscribed)
        {
            CompositionTarget.Rendering += OnFrame;
            _subscribed = true;
            _lastTick = _clock.Elapsed.TotalSeconds;
        }
        else if (!on && _subscribed)
        {
            CompositionTarget.Rendering -= OnFrame;
            _subscribed = false;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (_broken)
        {
            return;
        }

        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _lastTick, 0, 0.25); // real time: slow drawing makes it choppy, not slower
        _lastTick = now;

        // Nothing to animate (and no power to waste) while the window is minimized or the map is not on screen.
        if (!IsVisible || ActualWidth < 40 || ActualHeight < 40
            || Application.Current?.MainWindow is { WindowState: WindowState.Minimized })
        {
            return;
        }

        try
        {
            Update(dt);

            // Busy moments get every frame, the quiet floating 30 frames per second.
            var busy = _stage != Stage.None || _flying || _particles.Count > 0 || _freedAge >= 0 || IsScanning;
            _sinceRender += dt;
            if (busy || _sinceRender >= 1.0 / 30)
            {
                _sinceRender = 0;
                InvalidateVisual();
            }
        }
        catch (Exception)
        {
            Disable();
        }
    }

    /// <summary>Switches the animation off after an error: the map stays usable, the spaceman just disappears.</summary>
    private void Disable()
    {
        _broken = true;
        Subscribe(false);
        _stage = Stage.None;
        _flying = false;
        _queue.Clear();
        _rest.Clear();
        _particles.Clear();
        InvalidateVisual();
    }

    private void Update(double dt)
    {
        var reduced = ReducedMotion;
        _time += reduced ? 0 : dt;
        var s = FigureScale;
        PlaceIfNeeded();

        UpdateParticles(dt);
        if (_freedAge >= 0)
        {
            _freedAge += dt;
            if (_freedAge > 2.4)
            {
                _freedAge = -1;
            }
        }

        if (_flying)
        {
            _flightTime += dt;
            var t = Math.Min(1, _flightTime / _flightDuration);
            var eased = t * t * (3 - 2 * t);
            var distance = (_flightTo - _flightFrom).Length;
            var arc = Math.Min(40 * s, distance * 0.25) * Math.Sin(Math.PI * t);
            _pos = new Point(
                _flightFrom.X + (_flightTo.X - _flightFrom.X) * eased,
                _flightFrom.Y + (_flightTo.Y - _flightFrom.Y) * eased - arc);
            var dir = Math.Sign(_flightTo.X - _flightFrom.X);
            if (Math.Abs(_flightTo.X - _flightFrom.X) > 4)
            {
                _facing = dir < 0 ? 1 : -1;
            }

            _tilt = 9 * dir * Math.Sin(Math.PI * t);
            _flame = 1;
            if (!ReducedMotion && _random.NextDouble() < dt * 45)
            {
                SpawnTrail(FigureMatrix(s).Transform(new Point(17, 20)), s);
            }

            if (t >= 1)
            {
                _flying = false;
                _tilt = 0;
            }
        }
        else
        {
            _flame = Math.Max(0, _flame - dt * 3);
        }

        if (_stage != Stage.None)
        {
            UpdateSweep(dt, s);
        }
        else if (IsScanning)
        {
            UpdateScanning(s);
        }
        else if (!HasMap)
        {
            var center = EmptyPosition();
            if (!_flying)
            {
                // Standing on the moon, sweeping a little moon dust while he waits.
                _pos = center;
                _facing = 1;
                _tilt = -2 + 2 * Math.Sin(_time * 2 * Math.PI / 4.1);
                _broomAngle = 13 * Math.Sin(_time * 2 * Math.PI * 0.8);
                if (!ReducedMotion && _random.NextDouble() < dt * 9)
                {
                    SpawnDust(TipWorld(s * 1.25), DustBrush, s, 0.5);
                }
            }
        }
        else
        {
            UpdateIdle(dt, s, reduced);
        }
    }

    private void UpdateIdle(double dt, double s, bool reduced)
    {
        // Out of the way when the mouse comes close.
        _cornerCooldown = Math.Max(0, _cornerCooldown - dt);
        var mouse = Mouse.GetPosition(this);
        var inside = mouse.X >= 0 && mouse.Y >= 0 && mouse.X <= ActualWidth && mouse.Y <= ActualHeight;
        var chest = new Point(_pos.X, _pos.Y - 12 * s);
        if (!_flying && inside && _cornerCooldown <= 0 && (mouse - chest).Length < 85 * s)
        {
            _leftCorner = !_leftCorner;
            _cornerCooldown = 1.2;
            FlyTo(IdlePosition(), 0.8);
            return;
        }

        if (_flying)
        {
            return;
        }

        var home = IdlePosition();
        if ((home - _pos).Length > 3 * s + 6)
        {
            FlyTo(home, 0.7); // the map was resized
            return;
        }

        _facing = _leftCorner ? -1 : 1;
        _flame = Math.Max(_flame, 0.45);
        if (!reduced && _random.NextDouble() < dt * 12)
        {
            SpawnTrail(FigureMatrix(s).Transform(new Point(17, 20)), s * 0.7);
        }
        var bob = reduced ? 0 : Math.Sin(_time * 2 * Math.PI / 2.8) * 3.5 * s;
        _pos = new Point(home.X, home.Y + bob);
        _tilt = reduced ? 0 : 3 * Math.Sin(_time * 2 * Math.PI / 3.7);

        // Now and then a little sweep, to keep the place tidy.
        if (_fidgetTime < 0 && _time > _nextFidget && !reduced)
        {
            _fidgetTime = 0;
        }

        if (_fidgetTime >= 0)
        {
            _fidgetTime += dt;
            _broomAngle = 16 * Math.Sin(_fidgetTime * 2 * Math.PI * 3);
            if (_random.NextDouble() < dt * 30)
            {
                SpawnDust(TipWorld(s), DustBrush, s, 1);
            }

            if (_fidgetTime > 1.1)
            {
                _fidgetTime = -1;
                _nextFidget = _time + 12 + _random.NextDouble() * 10;
            }
        }
        else
        {
            _broomAngle = reduced ? 0 : 5 * Math.Sin(_time * 2 * Math.PI / 2.2);
        }
    }

    private void UpdateScanning(double s)
    {
        // A lazy figure eight over the map.
        var w = ActualWidth;
        var h = ActualHeight;
        var target = new Point(
            w / 2 + w * 0.26 * Math.Sin(_time * 0.8),
            h * 0.46 + h * 0.14 * Math.Sin(_time * 1.6));
        if (_flying)
        {
            return;
        }

        if ((target - _pos).Length > 60 * s)
        {
            FlyTo(target, 0.6);
            return;
        }

        var dx = target.X - _pos.X;
        if (Math.Abs(dx) > 0.3)
        {
            _facing = dx < 0 ? 1 : -1;
        }

        _tilt = Math.Clamp(dx * 2.2, -10, 10);
        _pos = target;
        _flame = 1;
        _broomAngle = 6 * Math.Sin(_time * 3);
    }

    private void UpdateSweep(double dt, double s)
    {
        _stageTime += dt;
        switch (_stage)
        {
            case Stage.FlyIn:
                if (!_flying)
                {
                    _facing = 1;
                    _stage = Stage.Sweep;
                    _stageTime = 0;
                    var width = _current?.Rect.Width ?? 40;
                    _stageDuration = Math.Clamp(width / (260 * s), 0.45, 1.4);
                }

                break;

            case Stage.Sweep:
            {
                var t = Math.Min(1, _stageTime / _stageDuration);
                _pos = new Point(_sweepFrom.X + (_sweepTo.X - _sweepFrom.X) * t, _sweepFrom.Y + Math.Sin(_stageTime * 9) * 1.5 * s);
                _facing = 1;
                _tilt = -6;
                _broomAngle = 20 * Math.Sin(_stageTime * 2 * Math.PI * 3.4);
                var tip = TipWorld(s);
                _tipX = tip.X;
                var color = _current is { } ghost ? SolidOf(ghost.Brush) : DustBrush;
                var count = Poisson(dt * 150);
                for (var i = 0; i < count; i++)
                {
                    SpawnDust(tip, _random.NextDouble() < 0.45 ? color : _random.NextDouble() < 0.6 ? DustBrush : _random.NextDouble() < 0.5 ? SparkBrush : TrailBrush, s, 1);
                }

                if (t >= 1)
                {
                    _tipX = double.NaN;
                    _current = null;
                    NextGhost();
                }

                break;
            }

            case Stage.Poof:
                if (_stageTime >= _stageDuration)
                {
                    _rest.Clear();
                    NextGhost();
                }

                break;

            case Stage.Return:
                if (!_flying)
                {
                    _stage = Stage.None;
                }

                break;
        }
    }

    private void NextGhost()
    {
        var s = FigureScale;
        if (_queue.Count > 0)
        {
            var ghost = _queue[0];
            _queue.RemoveAt(0);
            _current = ghost;
            var r = ghost.Rect;

            // The broom tip goes along the middle of the tile, from its right edge to its left edge.
            var tipY = Math.Max(r.Top + r.Height / 2, Math.Min(r.Bottom - 3, 100 * s));
            _sweepFrom = PositionForTip(new Point(r.Right - 2, tipY), s);
            _sweepTo = PositionForTip(new Point(r.Left, tipY), s);
            _stage = Stage.FlyIn;
            _stageTime = 0;
            FlyTo(_sweepFrom, Math.Clamp((_sweepFrom - _pos).Length / (900 * s), 0.3, 0.7));
            return;
        }

        if (_rest.Count > 0)
        {
            // The small ones go up in a puff all at once.
            _stage = Stage.Poof;
            _stageTime = 0;
            _stageDuration = 0.5;
            foreach (var ghost in _rest.Take(80))
            {
                var color = SolidOf(ghost.Brush);
                var center = new Point(ghost.Rect.X + ghost.Rect.Width / 2, ghost.Rect.Y + ghost.Rect.Height / 2);
                for (var i = 0; i < 6; i++)
                {
                    SpawnBurst(center, color, s);
                }
            }

            return;
        }

        _stage = Stage.Return;
        _broomAngle = 0;
        ShowFreed(_pos);
        FlyTo(IdlePosition(), 0.8);
    }

    private void ShowFreed(Point at)
    {
        if (string.IsNullOrEmpty(_freedText))
        {
            return;
        }

        var s = FigureScale;
        _freedAt = new Point(
            Math.Clamp(at.X, 90, Math.Max(90, ActualWidth - 90)),
            Math.Clamp(at.Y - 100 * s, 44, Math.Max(44, ActualHeight - 44)));
        _freedAge = 0;
        if (!ReducedMotion)
        {
            for (var i = 0; i < 26; i++)
            {
                SpawnBurst(_freedAt, _random.NextDouble() < 0.5 ? SparkBrush : TrailBrush, s);
            }
        }
    }

    private void FlyTo(Point target, double seconds)
    {
        PlaceIfNeeded();
        _flightFrom = _pos;
        _flightTo = target;
        _flightTime = 0;
        _flightDuration = Math.Max(0.05, seconds);
        _flying = true;
    }

    private void PlaceIfNeeded()
    {
        if (!double.IsNaN(_pos.X))
        {
            return;
        }

        if (!HasMap && !IsScanning && !ReducedMotion && ActualWidth > 0)
        {
            // First appearance: he flies in from the left.
            var target = EmptyPosition();
            _pos = new Point(-80, target.Y - 50);
            FlyTo(target, 1.5);
            return;
        }

        _pos = HasMap ? IdlePosition() : EmptyPosition();
    }

    private Point IdlePosition()
    {
        var s = FigureScale;
        return _leftCorner
            ? new Point(34 * s + 4, ActualHeight - 53 * s)
            : new Point(ActualWidth - 32 * s - 4, ActualHeight - 53 * s);
    }

    private Point EmptyPosition()
    {
        var s = FigureScale * 1.25;
        return new Point(ActualWidth / 2 + 6 * s, GroundTop() - 50 * s);
    }

    /// <summary>Top of the moon surface shown while there is nothing to show yet.</summary>
    private double GroundTop() => ActualHeight - Math.Min(ActualWidth * 0.08, ActualHeight * 0.2);

    /// <summary>A grey moon surface at the bottom of the empty map, with a few craters and a little dust.</summary>
    private void DrawMoonGround(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        var top = GroundTop();
        var radius = w * 1.4;
        var center = new Point(w / 2, top + radius);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawEllipse(GroundGlow, null, center, radius + 14, radius + 14);
        dc.DrawEllipse(GroundBrush, GroundEdge, center, radius, radius);
        foreach (var (fx, fy, rx) in GroundCraters)
        {
            var at = new Point(w * fx, top + (h - top) * fy);
            dc.DrawEllipse(GroundCrater, GroundCraterRim, at, rx * w, rx * w * 0.28);
        }

        dc.Pop();
    }

    /// <summary>Where the chest has to be so that the broom tip (broom held straight) is at <paramref name="tip"/>.</summary>
    private static Point PositionForTip(Point tip, double s) => new(tip.X - BroomTip.X * s, tip.Y - BroomTip.Y * s);

    private Matrix FigureMatrix(double scale)
    {
        var m = Matrix.Identity;
        m.Scale(_facing * scale, scale);
        m.Rotate(_tilt);
        m.Translate(_pos.X, _pos.Y);
        return m;
    }

    private Point TipWorld(double s) => FigureMatrix(s).Transform(Rotate(BroomTip, Pivot, _broomAngle));

    // ------------------------------------------------------------------ particles

    private sealed class Particle
    {
        public double X;
        public double Y;
        public double VX;
        public double VY;
        public double Age;
        public double Life;
        public double Size;
        public Brush Brush = Brushes.White;
    }

    private void SpawnDust(Point at, Brush brush, double s, double strength)
    {
        if (_particles.Count > 400)
        {
            return;
        }

        // Swept to the left (the way the broom moves), puffing up a little.
        _particles.Add(new Particle
        {
            X = at.X + (_random.NextDouble() - 0.5) * 8 * s,
            Y = at.Y + (_random.NextDouble() - 0.5) * 6 * s,
            VX = -(50 + _random.NextDouble() * 150) * s * strength * _facing,
            VY = -(10 + _random.NextDouble() * 90) * s,
            Life = 0.45 + _random.NextDouble() * 0.7,
            Size = (1.8 + _random.NextDouble() * 3.4) * s,
            Brush = brush,
        });
    }

    private void SpawnTrail(Point at, double s)
    {
        if (_particles.Count > 400)
        {
            return;
        }

        _particles.Add(new Particle
        {
            X = at.X + (_random.NextDouble() - 0.5) * 4 * s,
            Y = at.Y,
            VX = (_random.NextDouble() - 0.5) * 30 * s,
            VY = (40 + _random.NextDouble() * 60) * s,
            Life = 0.35 + _random.NextDouble() * 0.35,
            Size = (1.2 + _random.NextDouble() * 2) * s,
            Brush = _random.NextDouble() < 0.6 ? TrailBrush : SparkBrush,
        });
    }

    private void SpawnBurst(Point at, Brush brush, double s)
    {
        if (_particles.Count > 400)
        {
            return;
        }

        var angle = _random.NextDouble() * Math.PI * 2;
        var speed = (40 + _random.NextDouble() * 110) * s;
        _particles.Add(new Particle
        {
            X = at.X,
            Y = at.Y,
            VX = Math.Cos(angle) * speed,
            VY = Math.Sin(angle) * speed - 20 * s,
            Life = 0.4 + _random.NextDouble() * 0.5,
            Size = (1.4 + _random.NextDouble() * 2.6) * s,
            Brush = _random.NextDouble() < 0.7 ? brush : DustBrush,
        });
    }

    private void UpdateParticles(double dt)
    {
        var drag = Math.Exp(-2.6 * dt);
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                _particles.RemoveAt(i);
                continue;
            }

            p.X += p.VX * dt;
            p.Y += p.VY * dt;
            p.VX *= drag;
            p.VY = p.VY * drag - 12 * dt; // dust drifts upwards in the spaceship air
        }
    }

    private int Poisson(double mean)
    {
        var whole = (int)mean;
        return whole + (_random.NextDouble() < mean - whole ? 1 : 0);
    }

    // ------------------------------------------------------------------ drawing

    protected override void OnRender(DrawingContext dc)
    {
        if (_broken)
        {
            return;
        }

        try
        {
            Render(dc);
        }
        catch (Exception)
        {
            _broken = true; // OnFrame stops on its next call; throwing from here would end in a crash dialog
        }
    }

    private void Render(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 40 || h < 40)
        {
            return;
        }

        PlaceIfNeeded();
        var s = FigureScale;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        if (IsScanning)
        {
            if (HasMap)
            {
                dc.DrawRectangle(DimBrush, null, new Rect(0, 0, w, h));
            }

            DrawRadar(dc, s);
        }

        DrawGhosts(dc);

        var waiting = !HasMap && !IsScanning && _stage == Stage.None;
        var figureScale = waiting ? s * 1.25 : s;
        if (waiting)
        {
            DrawMoonGround(dc);
        }

        DrawFigure(dc, figureScale);
        DrawParticles(dc);

        if (IsScanning)
        {
            DrawCenteredText(dc, Loc.T("MapScanning"), TitleFont, 15, TitleBrush, new Point(w / 2, h - 52), dpi);
            DrawCenteredText(dc, ScanText ?? string.Empty, TextFont, 12.5, HintBrush, new Point(w / 2, h - 30), dpi);
        }
        else if (!HasMap && _stage == Stage.None)
        {
            var above = Math.Max(22, EmptyPosition().Y - 88 * figureScale); // above the antenna
            DrawCenteredText(dc, Loc.T("MapEmptyTitle"), TitleFont, 17, TitleBrush, new Point(w / 2, above - 14), dpi);
            DrawCenteredText(dc, Loc.T("MapEmptyHint"), TextFont, 12.5, HintBrush, new Point(w / 2, above + 8), dpi);
        }

        DrawSwoosh(dc, s, dpi);
        if (_freedAge >= 0 && _freedText is { } freed)
        {
            DrawFreedBubble(dc, freed, s, dpi);
        }
    }

    private void DrawGhosts(DrawingContext dc)
    {
        if (_stage == Stage.None)
        {
            return;
        }

        foreach (var ghost in _queue)
        {
            DrawGhost(dc, ghost.Rect, ghost.Brush);
        }

        if (_current is { } current)
        {
            var r = current.Rect;
            if (_stage == Stage.Sweep && !double.IsNaN(_tipX))
            {
                // Everything right of the broom tip is already swept away.
                var right = Math.Clamp(_tipX, r.Left, r.Right);
                r = new Rect(r.Left, r.Top, Math.Max(0, right - r.Left), r.Height);
            }

            if (r.Width > 0.5)
            {
                DrawGhost(dc, r, current.Brush);
            }
        }

        if (_rest.Count > 0)
        {
            var fade = _stage == Stage.Poof ? Math.Max(0, 1 - _stageTime / Math.Max(0.01, _stageDuration)) : 1;
            dc.PushOpacity(fade);
            foreach (var ghost in _rest.Take(400))
            {
                DrawGhost(dc, ghost.Rect, ghost.Brush);
            }

            dc.Pop();
        }
    }

    private static void DrawGhost(DrawingContext dc, Rect rect, Brush brush)
    {
        dc.DrawRectangle(brush, GhostEdge, rect);
    }

    private void DrawParticles(DrawingContext dc)
    {
        foreach (var p in _particles)
        {
            var life = 1 - p.Age / p.Life;
            dc.PushOpacity(Math.Clamp(life * 1.4, 0, 1));
            var size = p.Size * (0.5 + 0.5 * life);
            dc.DrawEllipse(p.Brush, null, new Point(p.X, p.Y), size, size);
            dc.Pop();
        }
    }

    private void DrawRadar(DrawingContext dc, double s)
    {
        var center = new Point(_pos.X, _pos.Y - 12 * s);
        for (var k = 0; k < 3; k++)
        {
            var phase = (_time / 1.8 + k / 3.0) % 1.0;
            var radius = (30 + 170 * phase) * s;
            var alpha = (byte)(150 * (1 - phase));
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, 0x4C, 0xD8, 0xF0)), 1.8);
            dc.DrawEllipse(null, pen, center, radius, radius);
        }
    }

    private void DrawFigure(DrawingContext dc, double scale)
    {
        var matrix = FigureMatrix(scale);

        // a faint glow so he stands out from the dark map
        dc.PushOpacity(0.3 + 0.15 * Math.Sin(_time * 2.1));
        dc.DrawEllipse(AuraBrush, null, matrix.Transform(new Point(0, -12)), 64 * scale, 64 * scale);
        dc.Pop();

        dc.PushTransform(new MatrixTransform(matrix));

        // shadow on the ground while he stands
        if (!_flying && !IsScanning && _stage != Stage.FlyIn)
        {
            dc.DrawEllipse(ShadowBrush, null, new Point(2, 49.5), 26, 3.4);
        }

        // comic jet flames under the backpack while flying
        if (_flame > 0.05)
        {
            foreach (var nx in new[] { 15.0, 26.0 })
            {
                var length = (9 + 10 * _flame + 2 * Math.Sin(_time * 30 + nx)) * _flame;
                dc.DrawGeometry(FlameOuter, ThinOutline, Flame(nx, 13, 3.4, length));
                dc.DrawGeometry(FlameInner, null, Flame(nx, 13, 1.7, length * 0.65));
            }
        }

        var backHand = Rotate(BackHand, Pivot, _broomAngle);
        var frontHand = Rotate(FrontHand, Pivot, _broomAngle);

        // far arm in half shadow
        var backElbow = Joint(BackShoulder, backHand, Limb, Limb, -1);
        Capsule(dc, BackShoulder, backElbow, 10, FarDots);
        Capsule(dc, backElbow, backHand, 9, FarDots);

        // life support backpack: lit front, dotted side, black edge, a label and vents, two thruster nozzles
        dc.DrawGeometry(PackBrush, null, Pack);
        dc.DrawGeometry(PackDots, null, PackSide);
        dc.DrawGeometry(SpotBlack, null, PackEdge);
        dc.DrawGeometry(null, Outline, Pack);
        dc.DrawRoundedRectangle(GreyBrush, FinePen, new Rect(13, -28, 8, 5), 1, 1);
        foreach (var y in new[] { -18.0, -14.0, -10.0 })
        {
            dc.DrawLine(FinePen, new Point(13, y), new Point(20, y));
        }

        foreach (var nx in new[] { 15.0, 26.0 })
        {
            dc.DrawRoundedRectangle(KnobBrush, ThinOutline, new Rect(nx - 2.5, 10, 5, 3), 1, 1);
        }

        // legs: the far one in half shadow; they dangle while he flies
        var dangle = _flying || IsScanning ? 1.0 : 0.0;
        var swing = 3 * dangle * Math.Sin(_time * 7);
        DrawLeg(dc, BackHip, new Point(BackFoot.X + swing, BackFoot.Y - 3 * dangle), far: true);
        DrawLeg(dc, FrontHip, new Point(FrontFoot.X - swing, FrontFoot.Y - 3 * dangle), far: false);

        // hard upper torso: lit front, dotted half shadow, black edge on the far side
        dc.DrawGeometry(SuitBrush, null, Brief);
        dc.DrawGeometry(SuitDots, null, BriefSide);
        dc.DrawGeometry(null, Outline, Brief);
        dc.DrawGeometry(SuitBrush, null, Torso);
        dc.DrawGeometry(SuitDots, null, TorsoShade);
        dc.DrawGeometry(SpotBlack, null, TorsoEdge);
        dc.DrawGeometry(null, HeavyOutline, Torso);
        dc.DrawRoundedRectangle(GreyBrush, FinePen, new Rect(-12, -1, 26, 3.2), 1, 1);

        // chest control module: a small screen, knobs, a red switch; fabric folds below
        dc.DrawRoundedRectangle(ModuleBrush, ThinOutline, new Rect(-12, -20, 15, 11), 2, 2);
        dc.DrawRoundedRectangle(ScreenBrush, FinePen, new Rect(-10.5, -18.5, 7, 4), 0.8, 0.8);
        var level = 2 + 2.5 * (0.5 + 0.5 * Math.Sin(_time * 2.3));
        dc.DrawLine(ScreenLine, new Point(-9.5, -16.5), new Point(-9.5 + level, -16.5));
        dc.DrawEllipse(KnobBrush, FinePen, new Point(-1.5, -16.5), 1.3, 1.3);
        dc.DrawEllipse(KnobBrush, FinePen, new Point(1.2, -16.5), 1.3, 1.3);
        dc.DrawEllipse(RedKnob, FinePen, new Point(-7, -11.5), 1.6, 1.6);
        dc.DrawEllipse(KnobBrush, FinePen, new Point(-2.5, -11.5), 1.6, 1.6);
        dc.DrawLine(FinePen, new Point(-11, -6), new Point(-4, -5.4));
        dc.DrawLine(FinePen, new Point(-11, -3.5), new Point(-4, -2.9));

        // shoulder with the mission patch
        dc.DrawEllipse(SuitBrush, Outline, new Point(-13, -21), 5.5, 5);
        dc.DrawEllipse(PatchBlue, FinePen, new Point(-13.4, -21.4), 2.8, 2.6);
        dc.DrawEllipse(White, null, new Point(-13.4, -21.4), 1.1, 1.1);

        // helmet: neck ring, shell with half shadow and a black edge, EVA lamp, gold visor
        dc.DrawEllipse(NeckBrush, ThinOutline, new Point(0, -28.5), 12, 3.6);
        dc.DrawGeometry(HelmetBrush, null, Helmet);
        dc.DrawGeometry(HelmetDots, null, HelmetHalfShadow);
        dc.DrawGeometry(SpotBlack, null, HelmetShadow);
        dc.DrawGeometry(null, HeavyOutline, Helmet);
        dc.DrawRoundedRectangle(ModuleBrush, ThinOutline, new Rect(9, -52, 7, 9), 2, 2);
        dc.PushOpacity(0.55 + 0.45 * Math.Sin(_time * 1.7));
        dc.DrawEllipse(LampGlow, null, new Point(7, -48), 7, 7);
        dc.Pop();
        dc.DrawRoundedRectangle(LampLight, FinePen, new Rect(5, -50.5, 4, 5), 1, 1);

        dc.DrawGeometry(VisorBrush, null, Visor);
        dc.PushClip(Visor);
        dc.DrawGeometry(VisorDots, null, VisorShade);
        dc.DrawGeometry(null, HorizonPen, Horizon);
        dc.DrawEllipse(MoonGlint, null, new Point(-1, -38.5), 2.2, 2.2);
        dc.DrawGeometry(Glare, null, GlareA);
        dc.DrawGeometry(SoftGlare, null, GlareB);
        dc.Pop();
        dc.DrawGeometry(null, Outline, Visor);
        dc.DrawGeometry(null, RimPen, HelmetRim);

        // the broom: wooden handle with grain, straw head with a shaded side and a red band
        dc.PushTransform(new RotateTransform(_broomAngle, Pivot.X, Pivot.Y));
        dc.DrawLine(HandleOutline, BroomTop, BroomJoin);
        dc.DrawLine(HandlePen, BroomTop, BroomJoin);
        dc.DrawLine(GrainPen, new Point(BroomTop.X - 1, BroomTop.Y + 0.6), new Point(BroomJoin.X + 1, BroomJoin.Y - 1.4));
        dc.DrawGeometry(StrawBrush, null, BroomHead);
        dc.DrawGeometry(StrawDots, null, BroomShade);
        foreach (var k in new[] { -0.8, -0.5, -0.2, 0.1, 0.4, 0.7 })
        {
            dc.DrawLine(FinePen, BroomPoint(6, k * 7), BroomPoint(21.5, k * 14));
        }

        dc.DrawGeometry(null, Outline, BroomHead);
        dc.DrawGeometry(BandBrush, ThinOutline, BroomBand);
        dc.DrawLine(FinePen, BroomPoint(1.5, -5.2), BroomPoint(1.5, 5.2));
        dc.Pop();

        // far glove on the handle, then the near arm with folds, wrist ring and glove over everything
        dc.DrawEllipse(BackGloveBrush, Outline, backHand, 4.6, 4.6);
        var frontElbow = Joint(FrontShoulder, frontHand, Limb, Limb, 1);
        Capsule(dc, FrontShoulder, frontElbow, 10.5, SuitBrush);
        Capsule(dc, frontElbow, frontHand, 9.5, SuitBrush);
        dc.DrawLine(LimbPen(SuitDots, 3), new Point(frontElbow.X + 2.2, frontElbow.Y - 0.6), new Point(frontHand.X + 3, frontHand.Y - 1.5));
        dc.DrawLine(FinePen, new Point(frontElbow.X - 3.5, frontElbow.Y - 1.6), new Point(frontElbow.X + 2.5, frontElbow.Y - 0.1));
        dc.DrawLine(FinePen, new Point(frontElbow.X - 3.5, frontElbow.Y + 1.2), new Point(frontElbow.X + 2.5, frontElbow.Y + 2.7));
        dc.DrawEllipse(WristBrush, ThinOutline, new Point(frontHand.X + 1.5, frontHand.Y - 4.6), 5, 2.4);
        dc.DrawEllipse(GloveBrush, Outline, frontHand, 5, 4.6);
        foreach (var k in new[] { -2.0, 0.0, 2.0 })
        {
            dc.DrawLine(FinePen, new Point(frontHand.X - 3.6, frontHand.Y + k), new Point(frontHand.X + 0.5, frontHand.Y + k + 1.2));
        }

        dc.Pop();
    }

    /// <summary>A leg from the hip to the foot: suit with a red stripe, knee folds and a half-shadow strip, a heavy boot.</summary>
    private static void DrawLeg(DrawingContext dc, Point hip, Point foot, bool far)
    {
        var knee = Joint(hip, foot, Shank, Shank, 1);
        var fill = far ? FarDots : SuitBrush;
        Capsule(dc, hip, knee, 12, fill);
        Capsule(dc, knee, foot, 11, fill);
        if (!far)
        {
            var middle = new Point((hip.X + knee.X) / 2, (hip.Y + knee.Y) / 2);
            var across = new Vector(knee.Y - hip.Y, hip.X - knee.X);
            across *= 5.6 / Math.Max(1e-3, across.Length);
            dc.DrawLine(StripePen, middle - across, middle + across);
            dc.DrawLine(LimbPen(SuitDots, 3.4), new Point(knee.X + 2.5, knee.Y - 3), new Point(foot.X + 2.8, foot.Y - 4));
            foreach (var k in new[] { -2.5, 0.0, 2.5 })
            {
                dc.DrawLine(FinePen, new Point(knee.X - 4, knee.Y + k - 1), new Point(knee.X + 1, knee.Y + k + 1.2));
            }
        }

        dc.PushTransform(new TranslateTransform(foot.X - 2, foot.Y + 1));
        dc.DrawGeometry(far ? FarBootBrush : BootBrush, Outline, Boot);
        dc.DrawRoundedRectangle(SpotBlack, null, new Rect(-10, 2.5, 19, 4), 1.4, 1.4);
        dc.DrawLine(BootShine, new Point(-8, -2), new Point(-3, -4.5));
        dc.Pop();
    }

    /// <summary>A round limb segment with an ink outline.</summary>
    private static void Capsule(DrawingContext dc, Point from, Point to, double width, Brush fill)
    {
        dc.DrawLine(LimbPen(SpotBlack, width + 3), from, to);
        dc.DrawLine(LimbPen(fill, width), from, to);
    }

    private static Pen LimbPen(Brush brush, double width)
    {
        if (!LimbPens.TryGetValue((brush, width), out var pen))
        {
            pen = Frozen(new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            LimbPens[(brush, width)] = pen;
        }

        return pen;
    }

    /// <summary>Where the elbow or knee is when the limb reaches from <paramref name="from"/> to <paramref name="to"/> (bend: +1 or -1).</summary>
    private static Point Joint(Point from, Point to, double upper, double lower, double bend)
    {
        var d = to - from;
        var length = Math.Clamp(d.Length, 1e-3, upper + lower - 0.01);
        var cos = (upper * upper + length * length - lower * lower) / (2 * upper * length);
        var angle = Math.Atan2(d.Y, d.X) + bend * Math.Acos(Math.Clamp(cos, -1, 1));
        return new Point(from.X + upper * Math.Cos(angle), from.Y + upper * Math.Sin(angle));
    }

    /// <summary>A drop-shaped flame hanging from a nozzle.</summary>
    private static Geometry Flame(double x, double top, double half, double length) => Curve(new Point(x - half, top), true,
        (new Point(x - half - 0.5, top + length * 0.7), new Point(x, top + length)),
        (new Point(x + half + 0.5, top + length * 0.7), new Point(x + half, top)));

    /// <summary>The ellipse minus the same ellipse moved by <paramref name="offset"/>: the shaded side of a round part.</summary>
    private static Geometry Crescent(Point center, double radiusX, double radiusY, Vector offset) => FrozenGeometry(new CombinedGeometry(
        GeometryCombineMode.Exclude,
        new EllipseGeometry(center, radiusX, radiusY),
        new EllipseGeometry(center + offset, radiusX, radiusY)));

    /// <summary>A halftone screen: dots in staggered rows, in figure units so they scale with him.</summary>
    private static Brush Dots(Color paper, Color dot, double spacing, double ratio)
    {
        var r = ratio * spacing / 2;
        var tile = new DrawingGroup();
        tile.Children.Add(new GeometryDrawing(new SolidColorBrush(paper), null, new RectangleGeometry(new Rect(0, 0, 2 * spacing, spacing))));
        var dots = new GeometryGroup();
        dots.Children.Add(new EllipseGeometry(new Point(spacing / 2, spacing / 2), r, r));
        dots.Children.Add(new EllipseGeometry(new Point(1.5 * spacing, 0), r, r));
        dots.Children.Add(new EllipseGeometry(new Point(1.5 * spacing, spacing), r, r));
        tile.Children.Add(new GeometryDrawing(new SolidColorBrush(dot), null, dots));
        var brush = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            Viewbox = new Rect(0, 0, 2 * spacing, spacing),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 2 * spacing, spacing),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>"SWUSCH!" in comic letters above the broom while he sweeps a file away.</summary>
    private void DrawSwoosh(DrawingContext dc, double s, double dpi)
    {
        if (_stage != Stage.Sweep || _stageDuration <= 0)
        {
            return;
        }

        var t = Math.Min(1, _stageTime / _stageDuration);
        var pop = Math.Min(1, _stageTime / 0.18);
        var size = (0.6 + 0.4 * pop) * (1 + 0.15 * Math.Sin(Math.PI * pop));
        var alpha = t > 0.75 ? Math.Max(0, (1 - t) / 0.25) : 1;
        var tip = TipWorld(s);
        var at = new Point(Math.Clamp(tip.X, 60, Math.Max(60, ActualWidth - 60)), Math.Clamp(tip.Y - 34 * s, 22, Math.Max(22, ActualHeight - 22)));
        DrawComicText(dc, Loc.T("SweepSwoosh"), 15 + 7 * s, ComicYellow, at, size, -8, alpha, dpi);
    }

    /// <summary>Letters with a thick black outline, scaled and turned around their center.</summary>
    private static void DrawComicText(DrawingContext dc, string text, double size, Brush fill, Point center, double scale, double angle, double alpha, double dpi)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, ComicFont, size, fill, dpi);
        var geometry = formatted.BuildGeometry(new Point(-formatted.Width / 2, -formatted.Height / 2));
        var m = Matrix.Identity;
        m.Scale(scale, scale);
        m.Rotate(angle);
        m.Translate(center.X, center.Y);
        dc.PushOpacity(alpha);
        dc.PushTransform(new MatrixTransform(m));
        dc.DrawGeometry(null, ComicTextOutline, geometry);
        dc.DrawGeometry(fill, null, geometry);
        dc.Pop();
        dc.Pop();
    }

    /// <summary>A comic speech bubble: "SAUBER!" and how much space was freed, with a tail pointing down at him.</summary>
    private void DrawFreedBubble(DrawingContext dc, string freed, double s, double dpi)
    {
        var t = _freedAge;
        var pop = Math.Min(1, t / 0.2);
        var size = (0.5 + 0.5 * pop) * (1 + 0.12 * Math.Sin(Math.PI * pop));
        var alpha = t > 1.9 ? Math.Max(0, (2.4 - t) / 0.5) : 1;
        var title = new FormattedText(Loc.T("SweepClean"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, ComicFont, 15 + 4 * s, SpotBlack, dpi);
        var line = new FormattedText(freed, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, TitleFont, 11 + 2 * s, ComicGrey, dpi);
        var rx = Math.Max(title.Width, line.Width) / 2 + 18;
        var ry = (title.Height + line.Height) / 2 + 9;
        var at = new Point(_freedAt.X, _freedAt.Y - 6 * t);
        var tail = Polygon(new Point(-9, ry * 0.6), new Point(7, ry * 0.75), new Point(16, ry + 16));

        var m = Matrix.Identity;
        m.Scale(size, size);
        m.Translate(at.X, at.Y);
        dc.PushOpacity(alpha);
        dc.PushTransform(new MatrixTransform(m));
        dc.DrawEllipse(null, BubblePen, new Point(0, 0), rx, ry);
        dc.DrawGeometry(null, BubblePen, tail);
        dc.DrawEllipse(White, null, new Point(0, 0), rx, ry);
        dc.DrawGeometry(White, null, tail);
        dc.DrawText(title, new Point(-title.Width / 2, -(title.Height + line.Height) / 2));
        dc.DrawText(line, new Point(-line.Width / 2, (title.Height - line.Height) / 2));
        dc.Pop();
        dc.Pop();
    }

    private static void DrawCenteredText(DrawingContext dc, string text, Typeface font, double size, Brush brush, Point center, double dpi)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, size, TextShadow, dpi);
        var origin = new Point(center.X - formatted.Width / 2, center.Y - formatted.Height / 2);
        dc.DrawText(formatted, new Point(origin.X + 1, origin.Y + 1.5));
        formatted.SetForegroundBrush(brush);
        dc.DrawText(formatted, origin);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A point in the broom head's frame (a along the handle towards the tip, b across) in figure coordinates.</summary>
    private static Point BroomPoint(double a, double b)
    {
        const double ux = -0.70710678;
        const double uy = 0.70710678;
        return new Point(BroomJoin.X + a * ux + b * uy, BroomJoin.Y + a * uy - b * ux);
    }

    private static Point Rotate(Point p, Point center, double degrees)
    {
        var rad = degrees * Math.PI / 180;
        var cos = Math.Cos(rad);
        var sin = Math.Sin(rad);
        var dx = p.X - center.X;
        var dy = p.Y - center.Y;
        return new Point(center.X + dx * cos - dy * sin, center.Y + dx * sin + dy * cos);
    }

    private static Brush SolidOf(Brush brush)
    {
        var color = brush switch
        {
            SolidColorBrush solid => solid.Color,
            GradientBrush { GradientStops.Count: > 1 } gradient => gradient.GradientStops[1].Color,
            _ => Color.FromRgb(0xE8, 0xDC, 0xC0),
        };

        if (!SolidCache.TryGetValue(color, out var cached))
        {
            cached = Solid(color);
            SolidCache[color] = cached;
        }

        return cached;
    }

    private static Geometry Arc(Point from, Point to, double radiusX, double radiusY)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(from, false, false);
            g.ArcTo(to, new Size(radiusX, radiusY), 0, false, SweepDirection.Clockwise, true, true);
        }

        return geometry;
    }

    private static Geometry Polygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], true, true);
            g.PolyLineTo(points.Skip(1).ToList(), true, true);
        }

        return geometry;
    }

    private static Point[] ArcPoints(Point center, double radiusX, double radiusY, double fromDegrees, double toDegrees, int steps = 20)
    {
        var points = new Point[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var a = (fromDegrees + (toDegrees - fromDegrees) * i / steps) * Math.PI / 180;
            points[i] = new Point(center.X + radiusX * Math.Cos(a), center.Y + radiusY * Math.Sin(a));
        }

        return points;
    }

    private static Geometry Polyline(Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], false, false);
            g.PolyLineTo(points.Skip(1).ToList(), true, true);
        }

        return geometry;
    }

    /// <summary>A path of straight lines (control point null) and quadratic curves.</summary>
    private static Geometry Curve(Point start, bool closed, params (Point? Control, Point To)[] segments)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(start, closed, closed);
            foreach (var (control, to) in segments)
            {
                if (control is { } c)
                {
                    g.QuadraticBezierTo(c, to, true, true);
                }
                else
                {
                    g.LineTo(to, true, true);
                }
            }
        }

        return geometry;
    }

    private static Color Rgb(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static Color Argb(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static Brush Linear(Point start, Point end, params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (offset, color) in stops)
        {
            brush.GradientStops.Add(new GradientStop(color, offset));
        }

        brush.Freeze();
        return brush;
    }

    private static Geometry FrozenGeometry(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }

    private static Brush Gradient(Color from, Color to, bool diagonal)
    {
        var brush = new LinearGradientBrush(from, to, diagonal ? new Point(0, 0) : new Point(0.5, 0), diagonal ? new Point(1, 1) : new Point(0.5, 1));
        brush.Freeze();
        return brush;
    }

    private static Brush Solid(Color color) => Frozen(new SolidColorBrush(color));

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static Pen FrozenPen(Color color, double thickness)
    {
        var pen = new Pen(Solid(color), thickness);
        pen.Freeze();
        return pen;
    }

    private static Pen RoundPen(Color color, double thickness)
    {
        var pen = new Pen(Solid(color), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }
}
