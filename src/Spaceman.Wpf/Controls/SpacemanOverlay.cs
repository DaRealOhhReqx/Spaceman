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

    // Points of the cartoon figure in its own coordinates (about 108 units tall: antenna ball -65, soles +43;
    // looking left, origin in the belly). The broom turns around Pivot, the hands hold it, elbows and knees bend.
    private static readonly Point BroomTop = new(14, -14);
    private static readonly Point BroomJoin = new(-24, 24);
    private static readonly Point BroomTip = BroomPoint(20, 0);
    private static readonly Point Pivot = new(-2.5, 2.5);
    private static readonly Point BackHand = new(4, -4);
    private static readonly Point FrontHand = new(-9, 9);
    private static readonly Point BackShoulder = new(10, -3);
    private static readonly Point FrontShoulder = new(-9, -2);
    private static readonly Point BackHip = new(8, 18);
    private static readonly Point FrontHip = new(-5, 18);
    private static readonly Point BackFoot = new(10, 34);
    private static readonly Point FrontFoot = new(-8, 34);
    private static readonly Point HelmetCenter = new(0, -28);
    private static readonly Point AntennaBase = new(7, -48);
    private static readonly Point AntennaBall = new(12.5, -62);
    private const double Limb = 7;     // upper and lower arm
    private const double Shank = 8.5;  // thigh and shin

    private static readonly Color Ink = Rgb(0x1B183A);
    private static readonly Pen Outline = RoundPen(Ink, 1.8);
    private static readonly Pen ThinOutline = RoundPen(Ink, 1.4);
    private static readonly Color Suit = Rgb(0xF7F8FF);
    private static readonly Color FarSuit = Rgb(0xCDD3EC);

    private static readonly Brush ShadowBrush = Solid(Argb(0x6E000008));
    private static readonly Brush SuitBrush = Solid(Suit);
    private static readonly Brush SuitShade = Solid(FarSuit);
    private static readonly Brush HelmetShade = Solid(Rgb(0xD6DBEE));
    private static readonly Brush Violet = Solid(Rgb(0x8A7CFF));
    private static readonly Brush LightViolet = Solid(Rgb(0xB3A9FF));
    private static readonly Brush Yellow = Solid(Rgb(0xFFC94D));
    private static readonly Brush White = Solid(Rgb(0xFFFFFF));
    private static readonly Brush PackBrush = Solid(Rgb(0xB7BFDC));
    private static readonly Brush PackShade = Solid(Rgb(0x9AA2C4));
    private static readonly Brush NozzleBrush = Solid(Rgb(0x6B6FA0));
    private static readonly Brush BootBrush = Solid(Rgb(0x6A5CF0));
    private static readonly Brush SoleBrush = Solid(Rgb(0x3E33B0));
    private static readonly Brush Shine = Solid(Argb(0x96FFFFFF));
    private static readonly Brush PanelBrush = Solid(Rgb(0x2B2A5E));
    private static readonly Brush RedButton = Solid(Rgb(0xFF5D73));
    private static readonly Brush CyanBrush = Solid(Rgb(0x4CD8F0));
    private static readonly Brush SkinBrush = Solid(Rgb(0xFFD3AE));
    private static readonly Brush HairBrush = Solid(Rgb(0x5B3A2E));
    private static readonly Brush EyeBrush = Solid(Ink);
    private static readonly Brush CheekBrush = Solid(Argb(0x96FF7F96));
    private static readonly Brush MouthBrush = Solid(Rgb(0x7A2840));
    private static readonly Brush TongueBrush = Solid(Rgb(0xFF8FA0));
    private static readonly Brush GlassTint = Solid(Argb(0x2678AAFF));
    private static readonly Brush VisorStar = Solid(Rgb(0xF4F6FF));
    private static readonly Brush FlameOuter = Solid(Rgb(0xFF9F43));
    private static readonly Brush FlameInner = Solid(Rgb(0xFFE27A));
    private static readonly Brush StrawBrush = Solid(Rgb(0xF6C453));
    private static readonly Brush BandBrush = Solid(Rgb(0xE8566A));

    private static readonly Pen EyelidPen = RoundPen(Ink, 1.4);
    private static readonly Pen ReflectionPen = RoundPen(Argb(0xDCFFFFFF), 2.2);
    private static readonly Pen AntennaOutline = RoundPen(Ink, 2.6);
    private static readonly Pen AntennaPen = RoundPen(Rgb(0xB7BFDC), 1.2);
    private static readonly Pen HandleOutline = RoundPen(Ink, 6.2);
    private static readonly Pen HandlePen = RoundPen(Rgb(0xC98A4B), 3.4);
    private static readonly Pen StrandPen = RoundPen(Rgb(0xD9982C), 1.0);
    private static readonly Dictionary<(Color, double), Pen> LimbPens = new();

    private static readonly Geometry Helmet = FrozenGeometry(new EllipseGeometry(HelmetCenter, 23, 23));
    private static readonly Geometry HelmetShadow = Crescent(HelmetCenter, 23, 23, new Vector(-6, -5));
    private static readonly Geometry Body = FrozenGeometry(new EllipseGeometry(new Point(2, 6), 15, 15.5));
    private static readonly Geometry BodyShadow = Crescent(new Point(2, 6), 15, 15.5, new Vector(-5, -3));
    private static readonly Geometry Pack = FrozenGeometry(new RectangleGeometry(new Rect(11, -8, 15, 26), 5, 5));
    private static readonly Geometry PackSide = FrozenGeometry(new RectangleGeometry(new Rect(19, -8, 7, 26), 4, 4));
    private static readonly Geometry Antenna = FrozenGeometry(Curve(AntennaBase, false, (null, new Point(9, -56)), (null, new Point(12, -61))));
    private static readonly Geometry Hair = HairGeometry();
    private static readonly Geometry Mouth = FrozenGeometry(Polygon(ArcPoints(new Point(-9, -22), 3.2, 2.8, 0, 180, 12)));
    private static readonly Geometry Reflection = FrozenGeometry(Polyline(ArcPoints(new Point(-6, -27), 11.5, 9.5, 280, 330, 10)));
    private static readonly Geometry Boot = FrozenGeometry(Curve(new Point(-8, 4), true,
        (new Point(-9.5, -5), new Point(-1, -5)), (null, new Point(3, -5)), (new Point(7, -5), new Point(7, 1)), (null, new Point(7, 4))));
    private static readonly Geometry BroomBand = FrozenGeometry(Polygon(
        BroomPoint(0, -4.5), BroomPoint(0, 4.5), BroomPoint(5, 6.2), BroomPoint(5, -6.2)));
    private static readonly Geometry Bristles = BristleGeometry();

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
            var tipY = Math.Max(r.Top + r.Height / 2, Math.Min(r.Bottom - 3, 106 * s));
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
            ? new Point(34 * s + 4, ActualHeight - 46 * s)
            : new Point(ActualWidth - 32 * s - 4, ActualHeight - 46 * s);
    }

    private Point EmptyPosition()
    {
        var s = FigureScale * 1.25;
        return new Point(ActualWidth / 2 + 6 * s, GroundTop() - 43 * s);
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
        dc.PushOpacity(0.45 + 0.3 * Math.Sin(_time * 2.1));
        dc.DrawEllipse(AuraBrush, null, matrix.Transform(new Point(0, -14)), 66 * scale, 66 * scale);
        dc.Pop();

        dc.PushTransform(new MatrixTransform(matrix));
        DrawOrbiters(dc, front: false);

        // shadow on the ground while he stands
        if (!_flying && !IsScanning && _stage != Stage.FlyIn)
        {
            dc.DrawEllipse(ShadowBrush, null, new Point(1, 43), 22, 3.2);
        }

        // cartoon jet flames under the backpack while flying
        if (_flame > 0.05)
        {
            foreach (var nx in new[] { 14.0, 22.0 })
            {
                var length = (9 + 10 * _flame + 2 * Math.Sin(_time * 30 + nx)) * _flame;
                dc.DrawGeometry(FlameOuter, ThinOutline, Flame(nx, 3.5, length));
                dc.DrawGeometry(FlameInner, null, Flame(nx, 1.8, length * 0.65));
            }
        }

        var backHand = Rotate(BackHand, Pivot, _broomAngle);
        var frontHand = Rotate(FrontHand, Pivot, _broomAngle);

        // far arm, behind the body
        var backElbow = Joint(BackShoulder, backHand, Limb, Limb, -1);
        Capsule(dc, BackShoulder, backElbow, 8.5, FarSuit);
        Capsule(dc, backElbow, backHand, 8.5, FarSuit);

        // backpack with two nozzles
        dc.DrawGeometry(PackBrush, null, Pack);
        dc.DrawGeometry(PackShade, null, PackSide);
        dc.DrawGeometry(null, Outline, Pack);
        foreach (var nx in new[] { 14.0, 22.0 })
        {
            dc.DrawRoundedRectangle(NozzleBrush, ThinOutline, new Rect(nx - 3, 15, 6, 4), 1.2, 1.2);
        }

        // short legs with big boots; they dangle while he flies
        var dangle = _flying || IsScanning ? 1.0 : 0.0;
        var swing = 2.5 * dangle * Math.Sin(_time * 7);
        DrawLeg(dc, BackHip, new Point(BackFoot.X + swing, BackFoot.Y - 2 * dangle), FarSuit);
        DrawLeg(dc, FrontHip, new Point(FrontFoot.X - swing, FrontFoot.Y - 2 * dangle), Suit);

        // round body with a belt and a little control panel
        dc.DrawGeometry(SuitBrush, null, Body);
        dc.DrawGeometry(SuitShade, null, BodyShadow);
        dc.DrawGeometry(null, Outline, Body);
        dc.DrawRoundedRectangle(Violet, ThinOutline, new Rect(-12.5, 14, 28.5, 5), 2.4, 2.4);
        dc.DrawRoundedRectangle(Yellow, ThinOutline, new Rect(-2.5, 14.6, 5, 3.8), 1, 1);
        dc.DrawRoundedRectangle(PanelBrush, ThinOutline, new Rect(1, 2, 10, 8), 2.5, 2.5);
        dc.DrawEllipse(RedButton, null, new Point(3.8, 6.4), 1.5, 1.5);
        dc.DrawEllipse(Yellow, null, new Point(7.4, 6.4), 1.5, 1.5);
        dc.PushOpacity(Math.Sin(_time * 3) > 0.3 ? 1 : 0.3);
        dc.DrawEllipse(CyanBrush, null, new Point(9, 3.8), 0.8, 0.8);
        dc.Pop();

        // antenna with a wobbling ball that sends little radio rings
        dc.PushTransform(new RotateTransform((_flying || IsScanning ? 9 : 5) * Math.Sin(_time * 3.2), AntennaBase.X, AntennaBase.Y));
        dc.DrawGeometry(null, AntennaOutline, Antenna);
        dc.DrawGeometry(null, AntennaPen, Antenna);
        for (var k = 0; k < 2; k++)
        {
            var ping = (_time / 1.6 + k * 0.5) % 1.0;
            var pingPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(190 * (1 - ping)), 0xFF, 0xC9, 0x4D)), 0.9);
            dc.DrawEllipse(null, pingPen, AntennaBall, 3.5 + 9 * ping, 3.5 + 9 * ping);
        }

        dc.DrawEllipse(Yellow, Outline, AntennaBall, 3.4, 3.4);
        dc.DrawEllipse(White, null, new Point(AntennaBall.X - 1.1, AntennaBall.Y - 1.2), 1, 1);
        dc.Pop();

        // big round helmet with an ear disc
        dc.DrawGeometry(White, null, Helmet);
        dc.DrawGeometry(HelmetShade, null, HelmetShadow);
        dc.DrawGeometry(null, Outline, Helmet);
        dc.DrawEllipse(Violet, Outline, new Point(19, -27), 5, 6);
        dc.DrawEllipse(LightViolet, null, new Point(19.6, -27), 2.2, 3);

        // the face behind the glass: hair, big eyes (blinking now and then), rosy cheeks, a smile
        dc.DrawEllipse(Violet, Outline, new Point(-6, -27), 18, 16);
        dc.DrawEllipse(SkinBrush, ThinOutline, new Point(-6, -27), 14.5, 12.5);
        dc.DrawGeometry(HairBrush, null, Hair);
        var blink = _time % 3.7 < 0.13;
        foreach (var (ex, rx) in new[] { (-14.0, 2.3), (-4.5, 2.6) })
        {
            if (blink)
            {
                dc.DrawLine(EyelidPen, new Point(ex - rx, -26.5), new Point(ex + rx, -26.5));
            }
            else
            {
                dc.DrawEllipse(EyeBrush, null, new Point(ex, -26.5), rx, rx * 1.35);
                dc.DrawEllipse(White, null, new Point(ex + 0.8, -27.8), rx * 0.42, rx * 0.42);
            }
        }

        dc.DrawEllipse(CheekBrush, null, new Point(-17, -21.5), 2.4, 1.5);
        dc.DrawEllipse(CheekBrush, null, new Point(-1, -21.5), 2.6, 1.6);
        dc.DrawGeometry(MouthBrush, EyelidPen, Mouth);
        dc.DrawEllipse(TongueBrush, null, new Point(-9, -20.2), 1.6, 0.8);
        dc.DrawEllipse(GlassTint, null, new Point(-6, -27), 14.5, 12.5);
        dc.DrawGeometry(null, ReflectionPen, Reflection);
        dc.DrawEllipse(White, null, new Point(6.2, -23.5), 1.1, 1.1);

        // the broom: wooden handle, red band, straw
        dc.PushTransform(new RotateTransform(_broomAngle, Pivot.X, Pivot.Y));
        dc.DrawLine(HandleOutline, BroomTop, BroomJoin);
        dc.DrawLine(HandlePen, BroomTop, BroomJoin);
        dc.DrawGeometry(StrawBrush, Outline, Bristles);
        foreach (var k in new[] { -0.6, -0.2, 0.2, 0.6 })
        {
            dc.DrawLine(StrandPen, BroomPoint(6, k * 8), BroomPoint(16.5, k * 14));
        }

        dc.DrawGeometry(BandBrush, ThinOutline, BroomBand);
        dc.Pop();

        // mitten hands; the near arm over the broom
        dc.DrawEllipse(SuitBrush, Outline, backHand, 5, 5);
        var frontElbow = Joint(FrontShoulder, frontHand, Limb, Limb, 1);
        Capsule(dc, FrontShoulder, frontElbow, 9, Suit);
        Capsule(dc, frontElbow, frontHand, 9, Suit);
        dc.DrawEllipse(Violet, ThinOutline, new Point(frontHand.X + 1.5, frontHand.Y - 3.5), 4.2, 2.6);
        dc.DrawEllipse(SuitBrush, Outline, frontHand, 5.2, 5.2);

        DrawOrbiters(dc, front: true);
        dc.Pop();
    }

    /// <summary>Two little stars circling the helmet; the half of the orbit behind him is drawn before the figure.</summary>
    private void DrawOrbiters(DrawingContext dc, bool front)
    {
        for (var k = 0; k < 2; k++)
        {
            var a = _time * 2.2 + k * Math.PI;
            if (Math.Sin(a) > 0 != front)
            {
                continue;
            }

            var orbiter = Rotate(new Point(HelmetCenter.X + 33 * Math.Cos(a), HelmetCenter.Y + 10 * Math.Sin(a)), HelmetCenter, -15);
            dc.DrawEllipse(OrbiterGlow, null, orbiter, 4.5, 4.5);
            dc.DrawEllipse(VisorStar, null, orbiter, 1.3, 1.3);
        }
    }

    /// <summary>A short leg from the hip to the foot and a big round boot.</summary>
    private static void DrawLeg(DrawingContext dc, Point hip, Point foot, Color suit)
    {
        var knee = Joint(hip, foot, Shank, Shank, 1);
        Capsule(dc, hip, knee, 10, suit);
        Capsule(dc, knee, foot, 10, suit);
        dc.PushTransform(new TranslateTransform(foot.X - 2, foot.Y + 3));
        dc.DrawGeometry(BootBrush, Outline, Boot);
        dc.DrawRoundedRectangle(SoleBrush, ThinOutline, new Rect(-8.5, 2.5, 16, 3), 1.4, 1.4);
        dc.DrawEllipse(Shine, null, new Point(-4, -2.5), 1.6, 1.0);
        dc.Pop();
    }

    /// <summary>A round limb segment with a bold cartoon outline.</summary>
    private static void Capsule(DrawingContext dc, Point from, Point to, double width, Color color)
    {
        dc.DrawLine(LimbPen(Ink, width + 3.6), from, to);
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

    /// <summary>A drop-shaped flame hanging from a nozzle.</summary>
    private static Geometry Flame(double x, double half, double length) => Curve(new Point(x - half, 17), true,
        (new Point(x - half - 0.5, 17 + length * 0.7), new Point(x, 17 + length)),
        (new Point(x + half + 0.5, 17 + length * 0.7), new Point(x + half, 17)));

    /// <summary>The ellipse minus the same ellipse moved by <paramref name="offset"/>: the shaded side of a round part.</summary>
    private static Geometry Crescent(Point center, double radiusX, double radiusY, Vector offset) => FrozenGeometry(new CombinedGeometry(
        GeometryCombineMode.Exclude,
        new EllipseGeometry(center, radiusX, radiusY),
        new EllipseGeometry(center + offset, radiusX, radiusY)));

    /// <summary>A brown fringe under the top of the visor.</summary>
    private static Geometry HairGeometry()
    {
        var arc = ArcPoints(new Point(-6, -27), 14.5, 12.5, 190, 350, 20);
        var segments = arc.Skip(1).Select(p => ((Point?)null, p)).ToList();
        segments.Add((new Point(-2, -35), new Point(-6, -33.5)));
        segments.Add((new Point(-12, -35.5), arc[0]));
        return FrozenGeometry(Curve(arc[0], true, segments.ToArray()));
    }

    /// <summary>A straw broom head with a scalloped end.</summary>
    private static Geometry BristleGeometry()
    {
        var segments = new List<(Point?, Point)> { (BroomPoint(10, -9.5), BroomPoint(18, -10.5)) };
        for (var i = 0; i < 4; i++)
        {
            var from = -10.5 + i * 5.25;
            segments.Add((BroomPoint(21, from + 2.625), BroomPoint(18, from + 5.25)));
        }

        segments.Add((BroomPoint(10, 9.5), BroomPoint(4, 6)));
        return FrozenGeometry(Curve(BroomPoint(4, -6), true, segments.ToArray()));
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
