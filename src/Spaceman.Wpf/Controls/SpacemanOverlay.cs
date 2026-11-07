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

    // Points of the figure in its own coordinates (about 105 units tall: helmet top -54, soles +51; looking left,
    // origin at the waist). The broom turns around Pivot, the hands hold it, arms and legs bend at their joints.
    private static readonly Point BroomTop = new(16, -24);
    private static readonly Point BroomJoin = new(-30, 22);
    private static readonly Point BroomTip = BroomPoint(23.5, 0);
    private static readonly Point Pivot = new(-4.2, -3.7);
    private static readonly Point BackHand = new(2.2, -10.2);
    private static readonly Point FrontHand = new(-10.7, 2.7);
    private static readonly Point BackShoulder = new(11, -15);
    private static readonly Point FrontShoulder = new(-12, -14);
    private static readonly Point BackHip = new(6, 15);
    private static readonly Point FrontHip = new(-6, 15);
    private static readonly Point BackFoot = new(12, 45);
    private static readonly Point FrontFoot = new(-13, 44);
    private static readonly Point HelmetCenter = new(0, -38);
    private static readonly Point AntennaBase = new(23, -22);
    private static readonly Point AntennaTip = new(26.5, -34);
    private const double Limb = 12;   // upper and lower arm
    private const double Shank = 16;  // thigh and shin

    private static readonly Color Ink = Rgb(0x151A35);
    private static readonly Pen Outline = FrozenPen(Ink, 1.0);
    private static readonly Pen VisorOutline = FrozenPen(Ink, 1.2);
    private static readonly Color FarSuit = Rgb(0xC6CCE0);
    private static readonly Color NearSuit = Rgb(0xF1F3F9);
    private static readonly Color ArmSuit = Rgb(0xF4F6FB);
    private static readonly Point Down0 = new(0.5, 0);
    private static readonly Point Down1 = new(0.5, 1);

    private static readonly Brush ShadowBrush = Solid(Argb(0x6E000008));
    private static readonly Brush FlameCore = Linear(Down0, Down1, (0, Rgb(0xE8F4FF)), (0.35, Argb(0xE64CD8F0)), (1, Argb(0x008A7CFF)));
    private static readonly Brush FlameGlow = Linear(Down0, Down1, (0, Argb(0x804CD8F0)), (0.5, Argb(0x408A7CFF)), (1, Argb(0x00D46BF0)));
    private static readonly Brush PackBrush = Linear(new Point(0, 0), new Point(1, 1), (0, Rgb(0xC3CAE0)), (1, Rgb(0x6E7699)));
    private static readonly Brush NozzleBrush = Linear(Down0, Down1, (0, Rgb(0x4A5070)), (1, Rgb(0x22263A)));
    private static readonly Brush StatusGreen = Solid(Rgb(0x5BD8A6));
    private static readonly Brush KneeBrush = Solid(Rgb(0xB8BFD6));
    private static readonly Brush BootBrush = Linear(Down0, Down1, (0, Rgb(0x454B6C)), (1, Rgb(0x23283F)));
    private static readonly Brush SuitBrush = Linear(new Point(0.2, 0), new Point(0.8, 1), (0, Rgb(0xFBFCFF)), (0.6, Rgb(0xDDE2F0)), (1, Rgb(0xAEB6D0)));
    private static readonly Brush BeltBrush = Linear(Down0, Down1, (0, Rgb(0xA9B0C8)), (1, Rgb(0x767E9C)));
    private static readonly Brush CyanBrush = Solid(Rgb(0x4CD8F0));
    private static readonly Brush ScreenBrush = Solid(Rgb(0x20263F));
    private static readonly Brush RedLight = Solid(Rgb(0xFF6070));
    private static readonly Brush AmberLight = Solid(Rgb(0xF2BE5C));
    private static readonly Brush PatchBrush = Solid(Rgb(0x6E68E8));
    private static readonly Brush NeckBrush = Linear(Down0, Down1, (0, Rgb(0xD7DCEB)), (1, Rgb(0x7E86A6)));
    private static readonly Brush HelmetBrush = Linear(new Point(0.15, 0.1), new Point(0.9, 1), (0, Rgb(0xFFFFFF)), (0.55, Rgb(0xE4E8F3)), (1, Rgb(0xA6AECB)));
    private static readonly Brush EarBrush = Solid(Rgb(0x9AA2BE));
    private static readonly Brush LampBrush = Solid(Rgb(0x3A4060));
    private static readonly Brush LampLight = Solid(Rgb(0xE8FBFF));
    private static readonly Brush VisorBrush = Linear(new Point(0.3, 0), new Point(0.6, 1), (0, Rgb(0xFFE9AE)), (0.45, Rgb(0xD9A142)), (1, Rgb(0x5E3B10)));
    private static readonly Brush VisorShade = Solid(Argb(0x46281A08));
    private static readonly Brush ReflectedMoon = Solid(Argb(0xE6F1F2F6));
    private static readonly Brush ReflectedCrater = Solid(Rgb(0xC9CBD4));
    private static readonly Brush VisorBand = Solid(Argb(0x40FFFFFF));
    private static readonly Brush VisorStar = Solid(Rgb(0xF4F6FF));
    private static readonly Brush GripBrush = Solid(Rgb(0x8A7CFF));
    private static readonly Brush BroomHeadBrush = Linear(Down0, Down1, (0, Rgb(0x3A4170)), (1, Rgb(0x1C2142)));
    private static readonly Brush BristleBrush = Linear(new Point(1, 0), new Point(0, 1), (0, Argb(0xF54CD8F0)), (0.55, Argb(0xC88A7CFF)), (1, Argb(0x50D46BF0)));
    private static readonly Brush GloveBrush = Solid(Rgb(0xE6E9F2));
    private static readonly Brush ElbowBrush = Solid(Rgb(0xC9CEE0));
    private static readonly Brush GlowBrush = Frozen(new RadialGradientBrush(new GradientStopCollection
    {
        new GradientStop(Argb(0x904CD8F0), 0), new GradientStop(Argb(0x388A7CFF), 0.6), new GradientStop(Argb(0x00D46BF0), 1),
    }));

    private static readonly Pen VentPen = RoundPen(Rgb(0x5A6280), 0.8);
    private static readonly Pen SolePen = RoundPen(Rgb(0x6A7294), 1.4);
    private static readonly Pen BootStripe = RoundPen(Argb(0xDC4CD8F0), 0.9);
    private static readonly Pen SeamPen = RoundPen(Rgb(0xA2AAC4), 0.6);
    private static readonly Pen HoseOutline = RoundPen(Rgb(0x15193A), 2.6);
    private static readonly Pen HosePen = RoundPen(Rgb(0x8E96B2), 1.8);
    private static readonly Pen HorizonPen = RoundPen(Argb(0xAA4CD8F0), 0.7);
    private static readonly Pen SpecularPen = RoundPen(Argb(0xD2FFFFFF), 1.6);
    private static readonly Pen CyanRim = RoundPen(Argb(0xDC4CD8F0), 1.2);
    private static readonly Pen MagentaRim = RoundPen(Argb(0xC8D46BF0), 1.0);
    private static readonly Pen SuitRim = RoundPen(Argb(0xC84CD8F0), 1.1);
    private static readonly Pen HandleOutline = RoundPen(Ink, 4.6);
    private static readonly Pen HandlePen = Frozen(new Pen(Linear(new Point(0, 0), new Point(1, 1), (0, Rgb(0xEEF1F8)), (1, Rgb(0x8E96B2))), 2.6)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
    });
    private static readonly Pen StrandPen = RoundPen(Argb(0xA0FFFFFF), 0.5);
    private static readonly Pen EmitterPen = RoundPen(Rgb(0x4CD8F0), 1.0);
    private static readonly Pen AntennaPen = RoundPen(Rgb(0x8E96B2), 1.0);
    private static readonly Dictionary<(Color, double), Pen> LimbPens = new();

    private static readonly Geometry Jetpack = FrozenGeometry(new RectangleGeometry(new Rect(9, -22, 18, 33), 4, 4));
    private static readonly Geometry[] Nozzles = { Nozzle(16), Nozzle(23) };
    private static readonly Geometry Torso = FrozenGeometry(Curve(new Point(-16, -14), true,
        (new Point(-16, -21), new Point(-9, -21)), (null, new Point(8, -21)), (new Point(15, -21), new Point(15, -14)),
        (null, new Point(13, 8)), (new Point(12.5, 12), new Point(8, 12)), (null, new Point(-8, 12)), (new Point(-12.5, 12), new Point(-13, 8))));
    private static readonly Geometry Belt = FrozenGeometry(new RectangleGeometry(new Rect(-12.5, 9.5, 25, 6), 2, 2));
    private static readonly Geometry Buckle = FrozenGeometry(new RectangleGeometry(new Rect(-3, 10.6, 6, 3.8), 1, 1));
    private static readonly Geometry ChestUnit = FrozenGeometry(new RectangleGeometry(new Rect(-11, -13, 13, 10), 2, 2));
    private static readonly Geometry Hose = FrozenGeometry(Curve(new Point(-4, -13), false, (new Point(2, -24), new Point(11, -18))));
    private static readonly Geometry NeckRing = FrozenGeometry(new EllipseGeometry(new Point(1, -22.5), 11.5, 3.6));
    private static readonly Geometry Helmet = FrozenGeometry(new EllipseGeometry(HelmetCenter, 16, 16));
    private static readonly Geometry Visor = FrozenGeometry(new EllipseGeometry(new Point(-5, -38), 12, 10.5));
    private static readonly Geometry VisorShadeArea = FrozenGeometry(Polygon(ArcPoints(new Point(-5, -38), 12, 10.5, 15, 165)));
    private static readonly Geometry Horizon = FrozenGeometry(Polyline(ArcPoints(new Point(-5, -32), 11, 4.5, 200, 340)));
    private static readonly Geometry Specular = FrozenGeometry(Polyline(ArcPoints(new Point(-5, -38), 9.5, 8, 200, 255)));
    private static readonly Geometry FrontRim = FrozenGeometry(Polyline(ArcPoints(HelmetCenter, 16.4, 16.4, 140, 215)));
    private static readonly Geometry BackRim = FrozenGeometry(Polyline(ArcPoints(HelmetCenter, 16.4, 16.4, -40, 30)));
    private static readonly Geometry BroomHead = FrozenGeometry(Polygon(
        BroomPoint(-1, -4.5), BroomPoint(-1, 4.5), BroomPoint(6, 5.5), BroomPoint(6, -5.5)));
    private static readonly Geometry Bristles = FrozenGeometry(Polygon(
        BroomPoint(6, -5), BroomPoint(6, 5), BroomPoint(22, 12), BroomPoint(23.5, 0), BroomPoint(22, -12)));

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
    private static readonly Brush FreedBrush = Solid(Color.FromRgb(0x5B, 0xC8, 0xA0));
    private static readonly Brush TextShadow = Solid(Color.FromArgb(200, 0, 0, 0));
    private static readonly Brush DustBrush = Solid(Color.FromRgb(0xD6, 0xD3, 0xCC));
    private static readonly Brush AuraBrush = Frozen(new RadialGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x50, 0x4C, 0xD8, 0xF0), 0.0),
            new GradientStop(Color.FromArgb(0x28, 0x8A, 0x7C, 0xFF), 0.55),
            new GradientStop(Color.FromArgb(0x00, 0xD4, 0x6B, 0xF0), 1.0),
        }));

    private static readonly Brush OrbiterGlow = Frozen(new RadialGradientBrush(
        Color.FromArgb(0xB0, 0x4C, 0xD8, 0xF0), Color.FromArgb(0, 0x4C, 0xD8, 0xF0)));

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
            Math.Clamp(at.Y - 70 * s, 30, Math.Max(30, ActualHeight - 30)));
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

        if (_freedAge >= 0 && _freedText is { } freed)
        {
            var t = _freedAge;
            var alpha = t < 0.15 ? t / 0.15 : t > 1.8 ? Math.Max(0, (2.4 - t) / 0.6) : 1;
            dc.PushOpacity(alpha);
            var at = new Point(_freedAt.X, _freedAt.Y - 26 * t);
            foreach (var (gx, gy) in new[] { (-1.5, 0.0), (1.5, 0.0), (0.0, -1.5), (0.0, 1.5) })
            {
                dc.PushOpacity(0.35);
                DrawCenteredText(dc, freed, TitleFont, 15 + 3 * s, TrailBrush, new Point(at.X + gx, at.Y + gy), dpi);
                dc.Pop();
            }

            DrawCenteredText(dc, freed, TitleFont, 15 + 3 * s, FreedBrush, at, dpi);
            dc.Pop();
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

        // a soft cosmic aura, breathing
        dc.PushOpacity(0.55 + 0.35 * Math.Sin(_time * 2.1));
        dc.DrawEllipse(AuraBrush, null, matrix.Transform(new Point(0, -10)), 70 * scale, 70 * scale);
        dc.Pop();

        dc.PushTransform(new MatrixTransform(matrix));
        DrawOrbiters(dc, front: false);

        // shadow on the ground while he stands
        if (!_flying && !IsScanning && _stage != Stage.FlyIn)
        {
            dc.DrawEllipse(ShadowBrush, null, new Point(0, 50), 26, 3.4);
        }

        // twin plasma jets under the pack while flying
        if (_flame > 0.05)
        {
            foreach (var nx in new[] { 16.0, 23.0 })
            {
                var length = (9 + 14 * _flame + 2.5 * Math.Sin(_time * 40 + nx)) * _flame;
                dc.DrawGeometry(FlameGlow, null, Polygon(new Point(nx - 4.6, 15), new Point(nx + 4.6, 15), new Point(nx, 15 + length * 1.3)));
                dc.DrawGeometry(FlameCore, null, Polygon(new Point(nx - 2.6, 15), new Point(nx + 2.6, 15), new Point(nx, 15 + length)));
            }
        }

        var backHand = Rotate(BackHand, Pivot, _broomAngle);
        var frontHand = Rotate(FrontHand, Pivot, _broomAngle);

        // far arm, behind body and pack
        var backElbow = Joint(BackShoulder, backHand, Limb, Limb, -1);
        Capsule(dc, BackShoulder, backElbow, 7.6, FarSuit);
        Capsule(dc, backElbow, backHand, 7.0, FarSuit);

        // jetpack: vents, a status light, an antenna sending pings, two nozzles
        dc.DrawLine(AntennaPen, AntennaBase, AntennaTip);
        dc.DrawEllipse(GlowBrush, null, AntennaTip, 4.2, 4.2);
        dc.DrawEllipse(CyanBrush, null, AntennaTip, 1.5, 1.5);
        for (var k = 0; k < 2; k++)
        {
            var ping = (_time / 1.6 + k * 0.5) % 1.0;
            var pingPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(200 * (1 - ping)), 0x4C, 0xD8, 0xF0)), 0.8);
            dc.DrawEllipse(null, pingPen, AntennaTip, 2.5 + 9 * ping, 2.5 + 9 * ping);
        }

        dc.DrawGeometry(PackBrush, Outline, Jetpack);
        dc.DrawLine(VentPen, new Point(12, -15), new Point(24, -15));
        dc.DrawLine(VentPen, new Point(12, -11), new Point(24, -11));
        dc.PushOpacity(Math.Sin(_time * 2.6) > 0.2 ? 1 : 0.35);
        dc.DrawEllipse(StatusGreen, null, new Point(23, -18), 1.3, 1.3);
        dc.Pop();
        foreach (var nozzle in Nozzles)
        {
            dc.DrawGeometry(NozzleBrush, Outline, nozzle);
        }

        // legs: knees bend, the feet dangle while he flies
        var dangle = _flying || IsScanning ? 1.0 : 0.0;
        var backFoot = new Point(BackFoot.X + 3.5 * dangle * Math.Sin(_time * 7 + 0.5), BackFoot.Y - 3 * dangle);
        var frontFoot = new Point(FrontFoot.X - 3.5 * dangle * Math.Sin(_time * 7), FrontFoot.Y - 3 * dangle);
        DrawLeg(dc, BackHip, backFoot, FarSuit);
        DrawLeg(dc, FrontHip, frontFoot, NearSuit);

        // suit with seams, belt with a glowing buckle
        dc.DrawGeometry(SuitBrush, Outline, Torso);
        dc.DrawLine(SeamPen, new Point(-2, -20), new Point(-1, 10));
        dc.DrawLine(SeamPen, new Point(-14, -6), new Point(12, -6));
        dc.DrawGeometry(BeltBrush, Outline, Belt);
        dc.DrawEllipse(GlowBrush, null, new Point(0, 12.5), 7, 4.5);
        dc.PushOpacity(0.75 + 0.25 * Math.Sin(_time * 3));
        dc.DrawGeometry(CyanBrush, null, Buckle);
        dc.Pop();

        // chest unit: a little level meter, a red and an amber light
        dc.DrawGeometry(ScreenBrush, Outline, ChestUnit);
        var bars = new[] { 2.5, 4.0, 3.0, 5.0 };
        for (var i = 0; i < bars.Length; i++)
        {
            var h = bars[i] * (0.55 + 0.45 * Math.Abs(Math.Sin(_time * 4.2 + i * 1.3)));
            dc.DrawRoundedRectangle(CyanBrush, null, new Rect(-9 + i * 2.4, -5.5 - h, 1.6, h), 0.4, 0.4);
        }

        dc.PushOpacity(Math.Sin(_time * 3) > 0.4 ? 1 : 0.3);
        dc.DrawEllipse(RedLight, null, new Point(0, -10.5), 0.9, 0.9);
        dc.Pop();
        dc.DrawEllipse(AmberLight, null, new Point(0, -7.5), 0.9, 0.9);

        // hose to the pack, mission patch, neck ring
        dc.DrawGeometry(null, HoseOutline, Hose);
        dc.DrawGeometry(null, HosePen, Hose);
        dc.DrawEllipse(PatchBrush, Outline, new Point(-12.5, -15.5), 3.2, 3.2);
        dc.DrawEllipse(CyanBrush, null, new Point(-12.5, -15.5), 1.2, 1.2);
        dc.DrawGeometry(NeckBrush, Outline, NeckRing);

        // helmet: white shell, ear piece, head lamp
        dc.DrawGeometry(HelmetBrush, Outline, Helmet);
        dc.DrawEllipse(EarBrush, Outline, new Point(11.5, -37), 3.2, 4.2);
        dc.DrawRoundedRectangle(LampBrush, Outline, new Rect(6, -52, 6, 3), 1, 1);
        dc.PushOpacity(0.6 + 0.4 * Math.Sin(_time * 1.7));
        dc.DrawEllipse(GlowBrush, null, new Point(9, -50.5), 6, 3.5);
        dc.Pop();
        dc.DrawEllipse(LampLight, null, new Point(9, -50.5), 2.4, 1.3);

        // gold visor with the moon, stars and the horizon mirrored in it
        dc.DrawGeometry(VisorBrush, VisorOutline, Visor);
        dc.PushClip(Visor);
        dc.DrawGeometry(VisorShade, null, VisorShadeArea);
        dc.DrawGeometry(null, HorizonPen, Horizon);
        dc.DrawEllipse(ReflectedMoon, null, new Point(1.5, -35), 2.6, 2.6);
        dc.DrawEllipse(ReflectedCrater, null, new Point(0.8, -35.5), 0.6, 0.6);
        foreach (var (sx, sy, phase) in new[] { (-9.0, -40.0, 0.0), (-4.0, -43.0, 1.7), (-11.0, -34.0, 3.1) })
        {
            dc.PushOpacity(0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(_time * 3 + phase)));
            dc.DrawEllipse(VisorStar, null, new Point(sx, sy), 0.5, 0.5);
            dc.Pop();
        }

        var band = -22 + (_time * 14 % 46);
        dc.DrawGeometry(VisorBand, null, Polygon(
            new Point(band, -50), new Point(band + 4, -50), new Point(band - 4, -26), new Point(band - 8, -26)));
        dc.Pop();
        dc.DrawGeometry(null, SpecularPen, Specular);

        // rim light: cyan on the front, magenta on the back
        dc.DrawGeometry(null, CyanRim, FrontRim);
        dc.DrawGeometry(null, MagentaRim, BackRim);
        dc.DrawLine(SuitRim, new Point(-15.6, -12), new Point(-12.8, 7));

        // the plasma broom, swinging around the hands
        dc.PushTransform(new RotateTransform(_broomAngle, Pivot.X, Pivot.Y));
        dc.DrawLine(HandleOutline, BroomTop, BroomJoin);
        dc.DrawLine(HandlePen, BroomTop, BroomJoin);
        dc.DrawEllipse(GripBrush, Outline, new Point(BroomTop.X - 6, BroomTop.Y + 6), 1.8, 1.8);
        dc.PushOpacity(0.6 + 0.4 * Math.Sin(_time * 5));
        dc.DrawEllipse(GlowBrush, null, BroomPoint(15, 0), 17, 17);
        dc.Pop();
        dc.DrawGeometry(BristleBrush, null, Bristles);
        foreach (var k in new[] { -0.8, -0.4, 0.0, 0.4, 0.8 })
        {
            dc.DrawLine(StrandPen, BroomPoint(7, k * 4), BroomPoint(21.5, k * 10));
            var f = (_time * 1.4 + (k + 1) * 0.37) % 1.0; // plasma running down to the tip
            dc.PushOpacity(1 - f);
            dc.DrawEllipse(VisorStar, null, BroomPoint(7 + 14.5 * f, k * (4 + 6 * f)), 0.7, 0.7);
            dc.Pop();
        }

        dc.DrawGeometry(BroomHeadBrush, Outline, BroomHead);
        dc.DrawLine(EmitterPen, BroomPoint(5.6, -5), BroomPoint(5.6, 5));
        dc.Pop();

        // hands: far glove on the handle, then the near arm over everything
        dc.DrawEllipse(GloveBrush, Outline, backHand, 4.2, 4.2);
        dc.DrawEllipse(PatchBrush, null, new Point(backHand.X + 3.2, backHand.Y - 2.2), 2.6, 2.6);
        var frontElbow = Joint(FrontShoulder, frontHand, Limb, Limb, 1);
        Capsule(dc, FrontShoulder, frontElbow, 8.0, ArmSuit);
        Capsule(dc, frontElbow, frontHand, 7.4, ArmSuit);
        dc.DrawEllipse(ElbowBrush, Outline, frontElbow, 3.4, 3.2);
        dc.DrawEllipse(GloveBrush, Outline, frontHand, 4.5, 4.5);
        dc.DrawEllipse(CyanBrush, null, new Point(frontHand.X + 1.5, frontHand.Y - 3.2), 1.0, 1.0);

        DrawOrbiters(dc, front: true);
        dc.Pop();
    }

    /// <summary>Two little lights circling the helmet; the half of the orbit behind him is drawn before the figure.</summary>
    private void DrawOrbiters(DrawingContext dc, bool front)
    {
        for (var k = 0; k < 2; k++)
        {
            var a = _time * 2.2 + k * Math.PI;
            if (Math.Sin(a) > 0 != front)
            {
                continue;
            }

            var orbiter = Rotate(new Point(HelmetCenter.X + 30 * Math.Cos(a), HelmetCenter.Y + 9 * Math.Sin(a)), HelmetCenter, -15);
            dc.DrawEllipse(OrbiterGlow, null, orbiter, 4.5, 4.5);
            dc.DrawEllipse(VisorStar, null, orbiter, 1.3, 1.3);
        }
    }

    /// <summary>A leg from the hip to the foot: thigh, knee pad, shin and a boot with a glowing stripe.</summary>
    private static void DrawLeg(DrawingContext dc, Point hip, Point foot, Color suit)
    {
        var knee = Joint(hip, foot, Shank, Shank, 1);
        Capsule(dc, hip, knee, 9.0, suit);
        Capsule(dc, knee, foot, 8.2, suit);
        dc.DrawEllipse(KneeBrush, Outline, knee, 3.6, 3.3);
        var boot = new Point(foot.X - 1.5, foot.Y + 2);
        dc.DrawRoundedRectangle(BootBrush, Outline, new Rect(boot.X - 8.5, boot.Y - 4.5, 17, 9), 3.5, 3.5);
        dc.DrawLine(SolePen, new Point(boot.X - 7.5, boot.Y + 3.4), new Point(boot.X + 7.5, boot.Y + 3.4));
        dc.DrawLine(BootStripe, new Point(boot.X - 6, boot.Y - 1), new Point(boot.X + 4, boot.Y - 1));
    }

    /// <summary>A rounded limb segment with an ink outline.</summary>
    private static void Capsule(DrawingContext dc, Point from, Point to, double width, Color color)
    {
        dc.DrawLine(LimbPen(Ink, width + 2), from, to);
        dc.DrawLine(LimbPen(color, width), from, to);
    }

    private static Pen LimbPen(Color color, double width)
    {
        if (!LimbPens.TryGetValue((color, width), out var pen))
        {
            pen = RoundPen(color, width);
            LimbPens[(color, width)] = pen;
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

    private static Geometry Nozzle(double x) => FrozenGeometry(Polygon(
        new Point(x - 3, 10.5), new Point(x + 3, 10.5), new Point(x + 2.2, 15.5), new Point(x - 2.2, 15.5)));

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
