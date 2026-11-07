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

    // Points of the figure in its own coordinates (about 100 units tall, looking left, origin in the chest).
    private static readonly Point Pivot = new(-3.5, 0.5);
    private static readonly Point BroomTop = new(20, -23.5);
    private static readonly Point BroomJoin = new(-28, 24.5);
    private static readonly Point BroomTip = new(-42.1, 38.6);
    private static readonly Point BackShoulder = new(12, -9);
    private static readonly Point FrontShoulder = new(-11, -9);
    private static readonly Point BackGlove = new(2, -5);
    private static readonly Point FrontGlove = new(-9, 6);
    private static readonly Point BackCuff = new(3.6, -6.6);
    private static readonly Point FrontCuff = new(-10.2, 3.6);
    private static readonly Point FrontHip = new(-5, 13);
    private static readonly Point BackHip = new(8, 13);
    private static readonly Vector FrontLeg = new(-5, 14);
    private static readonly Vector BackLeg = new(5, 14);

    private static readonly Color Ink = Color.FromRgb(0x1B, 0x21, 0x40);
    private static readonly Pen Outline = FrozenPen(Ink, 1.1);
    private static readonly Brush SuitBrush = Gradient(Color.FromRgb(0xF8, 0xF9, 0xFC), Color.FromRgb(0xBE, 0xC4, 0xD6), false);
    private static readonly Brush HelmetBrush = Gradient(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xC5, 0xCA, 0xDD), true);
    private static readonly Brush RimBrush = Solid(Color.FromRgb(0xC9, 0xA4, 0x5A));
    private static readonly Brush GlassBrush = Gradient(Color.FromRgb(0x18, 0x1E, 0x4A), Color.FromRgb(0x34, 0x40, 0x8C), false);
    private static readonly Brush MoonBrush = Solid(Color.FromRgb(0xB9, 0xBD, 0xC8));
    private static readonly Brush CraterBrush = Solid(Color.FromRgb(0x96, 0x9A, 0xA8));
    private static readonly Brush PackBrush = Gradient(Color.FromRgb(0xA0, 0xA8, 0xC0), Color.FromRgb(0x68, 0x70, 0x8E), false);
    private static readonly Brush NeckBrush = Solid(Color.FromRgb(0x82, 0x8A, 0xA8));
    private static readonly Brush PanelBrush = Solid(Color.FromRgb(0x2A, 0x31, 0x50));
    private static readonly Brush BeltBrush = Solid(Color.FromRgb(0x96, 0x9C, 0xB2));
    private static readonly Brush BootBrush = Solid(Color.FromRgb(0x3D, 0x42, 0x58));
    private static readonly Brush GloveBrush = Solid(Color.FromRgb(0xDD, 0xE1, 0xEC));
    private static readonly Brush CuffBrush = Solid(Color.FromRgb(0x7C, 0x86, 0xFF));
    private static readonly Brush BristleBrush = Gradient(Color.FromRgb(0xE0, 0xC0, 0x7C), Color.FromRgb(0xBC, 0x93, 0x52), false);
    private static readonly Brush BindingBrush = Solid(Color.FromRgb(0x7C, 0x46, 0x3A));
    private static readonly Brush[] LedBrushes =
    {
        Solid(Color.FromRgb(0x8E, 0x97, 0xFF)), Solid(Color.FromRgb(0x5C, 0xC8, 0xE8)), Solid(Color.FromRgb(0xE8, 0xB8, 0x5C)),
    };
    private static readonly Brush AntennaGlow = Solid(Color.FromArgb(0x50, 0x8E, 0x97, 0xFF));
    private static readonly Brush ShadowBrush = Solid(Color.FromArgb(0x60, 0x00, 0x00, 0x08));
    private static readonly Brush FlameBrush = Frozen(new LinearGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(255, 0xE8, 0xEC, 0xFF), 0),
            new GradientStop(Color.FromArgb(220, 0x8E, 0x97, 0xFF), 0.45),
            new GradientStop(Color.FromArgb(0, 0x5C, 0xC8, 0xE8), 1),
        },
        new Point(0.5, 0),
        new Point(0.5, 1)));

    private static readonly Pen LimbOutline = RoundPen(Ink, 10.7);
    private static readonly Pen ArmPen = RoundPen(Color.FromRgb(0xF4, 0xF5, 0xFA), 8.5);
    private static readonly Pen BackArmPen = RoundPen(Color.FromRgb(0xC4, 0xC9, 0xDC), 8.5);
    private static readonly Pen LegOutline = RoundPen(Ink, 11.7);
    private static readonly Pen LegPen = RoundPen(Color.FromRgb(0xEE, 0xF0, 0xF7), 9.5);
    private static readonly Pen BackLegPen = RoundPen(Color.FromRgb(0xC8, 0xCD, 0xE0), 9.5);
    private static readonly Pen HandleOutline = RoundPen(Ink, 5.6);
    private static readonly Pen HandlePen = RoundPen(Color.FromRgb(0xB5, 0x8A, 0x57), 3.4);
    private static readonly Pen StrandPen = FrozenPen(Color.FromRgb(0xA8, 0x80, 0x46), 0.8);
    private static readonly Pen VentPen = RoundPen(Color.FromRgb(0x46, 0x4C, 0x64), 1.2);
    private static readonly Pen SolePen = RoundPen(Color.FromRgb(0x60, 0x66, 0x80), 1.4);
    private static readonly Pen AntennaPen = RoundPen(Color.FromRgb(0x96, 0x9C, 0xB2), 1.0);
    private static readonly Pen ShinePen = RoundPen(Color.FromArgb(0xD0, 0xE6, 0xEB, 0xFF), 1.8);

    private static readonly Geometry Torso = FrozenGeometry(new RectangleGeometry(new Rect(-15, -15, 30, 30), 9, 9));
    private static readonly Geometry ChestPanel = FrozenGeometry(new RectangleGeometry(new Rect(-11, -9, 12, 9), 2, 2));
    private static readonly Geometry Belt = FrozenGeometry(new RectangleGeometry(new Rect(-15, 9, 30, 4), 1, 1));
    private static readonly Geometry Backpack = FrozenGeometry(new RectangleGeometry(new Rect(9, -14, 16, 27), 4, 4));
    private static readonly Geometry NeckRing = FrozenGeometry(new EllipseGeometry(new Point(3, -15.5), 13, 3.8));
    private static readonly Geometry Helmet = FrozenGeometry(new EllipseGeometry(new Point(2, -34), 20, 20));
    private static readonly Geometry VisorRim = FrozenGeometry(new EllipseGeometry(new Point(-4, -34), 15.2, 12.6));
    private static readonly Geometry Glass = FrozenGeometry(new EllipseGeometry(new Point(-4, -34), 13.8, 11.3));
    private static readonly Geometry VisorShine = FrozenGeometry(Arc(new Point(-15.5, -36), new Point(-8, -43.6), 12.5, 10.5));
    private static readonly Geometry Bristles = FrozenGeometry(Polygon(
        BroomPoint(4.5, -6), BroomPoint(4.5, 6), BroomPoint(20, 11.5), BroomPoint(20, -11.5)));
    private static readonly Geometry BroomBinding = FrozenGeometry(Polygon(
        BroomPoint(-0.5, -6.5), BroomPoint(-0.5, 6.5), BroomPoint(5, 6.5), BroomPoint(5, -6.5)));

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

    private static readonly Brush ScarfBrush = Frozen(new LinearGradientBrush(
        Color.FromRgb(0xE0, 0x5C, 0xD0), Color.FromRgb(0x8A, 0x7C, 0xFF), 0));

    private static readonly Brush VisorBand = Solid(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
    private static readonly Brush VisorStar = Solid(Color.FromRgb(0xF4, 0xF6, 0xFF));
    private static readonly Pen ScarfEdge = FrozenPen(Color.FromArgb(0xB0, 0x1B, 0x21, 0x40), 0.8);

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
            ? new Point(34 * s + 4, ActualHeight - 40 * s)
            : new Point(ActualWidth - 32 * s - 4, ActualHeight - 40 * s);
    }

    private Point EmptyPosition()
    {
        var s = FigureScale * 1.25;
        return new Point(ActualWidth / 2 + 6 * s, GroundTop() - 37 * s);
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
        // a soft cosmic aura, breathing
        var chest = FigureMatrix(scale).Transform(new Point(2, -14));
        dc.PushOpacity(0.55 + 0.35 * Math.Sin(_time * 2.1));
        dc.DrawEllipse(AuraBrush, null, chest, 66 * scale, 66 * scale);
        dc.Pop();

        dc.PushTransform(new MatrixTransform(FigureMatrix(scale)));

        // soft shadow on the ground while he stands
        if (!_flying && !IsScanning && _stage != Stage.FlyIn)
        {
            dc.DrawEllipse(ShadowBrush, null, new Point(1, 36.5), 22, 3.2);
        }

        // jet flame under the backpack while flying
        if (_flame > 0.05)
        {
            var length = (9 + 8 * _flame + 3 * Math.Sin(_time * 40)) * _flame;
            var flame = new StreamGeometry();
            using (var g = flame.Open())
            {
                g.BeginFigure(new Point(12.5, 13), true, true);
                g.BezierTo(new Point(13, 13 + length * 0.6), new Point(16, 13 + length), new Point(17, 13 + length), true, true);
                g.BezierTo(new Point(18, 13 + length), new Point(21, 13 + length * 0.6), new Point(21.5, 13), true, true);
            }

            flame.Freeze();
            dc.DrawGeometry(FlameBrush, null, flame);
        }

        var backGlove = Rotate(BackGlove, Pivot, _broomAngle);
        var frontGlove = Rotate(FrontGlove, Pivot, _broomAngle);

        // far arm, behind the body
        dc.DrawLine(LimbOutline, BackShoulder, backGlove);
        dc.DrawLine(BackArmPen, BackShoulder, backGlove);

        // life support backpack with vents
        dc.DrawGeometry(PackBrush, Outline, Backpack);
        dc.DrawLine(VentPen, new Point(13, -6), new Point(21, -6));
        dc.DrawLine(VentPen, new Point(13, -2), new Point(21, -2));
        DrawScarf(dc);

        // legs dangle a little while flying
        var swing = _flying || IsScanning ? 10 * Math.Sin(_time * 7) : 0;
        DrawLeg(dc, BackHip, Rotate(BackLeg, -swing), BackLegPen, back: true);
        DrawLeg(dc, FrontHip, Rotate(FrontLeg, swing), LegPen, back: false);

        // suit with chest panel and belt
        dc.DrawGeometry(SuitBrush, Outline, Torso);
        dc.DrawGeometry(PanelBrush, null, ChestPanel);
        for (var i = 0; i < LedBrushes.Length; i++)
        {
            var blink = i == 0 && Math.Sin(_time * 3) > 0.6 ? 0.35 : 1.0;
            dc.PushOpacity(blink);
            dc.DrawEllipse(LedBrushes[i], null, new Point(-8 + 3 * i, -4.5), 1.1, 1.1);
            dc.Pop();
        }

        dc.DrawGeometry(BeltBrush, null, Belt);
        dc.DrawGeometry(NeckBrush, Outline, NeckRing);

        // helmet: white shell, gold rim, deep blue visor with the moon in it, a light on the antenna
        dc.DrawLine(AntennaPen, new Point(14, -49), new Point(19, -59));
        dc.DrawEllipse(AntennaGlow, null, new Point(19, -60), 3.6, 3.6);
        dc.DrawEllipse(LedBrushes[0], null, new Point(19, -60), 1.9, 1.9);
        for (var k = 0; k < 2; k++)
        {
            var ping = (_time / 1.6 + k * 0.5) % 1.0;
            var pingPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(200 * (1 - ping)), 0x4C, 0xD8, 0xF0)), 0.8);
            dc.DrawEllipse(null, pingPen, new Point(19, -60), 2.5 + 9 * ping, 2.5 + 9 * ping);
        }
        dc.DrawGeometry(HelmetBrush, Outline, Helmet);
        dc.DrawGeometry(RimBrush, Outline, VisorRim);
        dc.DrawGeometry(GlassBrush, null, Glass);
        dc.DrawEllipse(MoonBrush, null, new Point(2.5, -29.5), 3.4, 3.4);
        dc.DrawEllipse(CraterBrush, null, new Point(1.5, -30.3), 0.8, 0.8);
        dc.DrawEllipse(CraterBrush, null, new Point(3.6, -28.4), 0.6, 0.6);
        dc.DrawGeometry(null, ShinePen, VisorShine);
        dc.PushClip(Glass);
        var band = -26 + (_time * 14 % 52);
        dc.DrawGeometry(VisorBand, null, Polygon(
            new Point(band, -48), new Point(band + 5, -48), new Point(band - 5, -20), new Point(band - 10, -20)));
        foreach (var (sx, sy, sr, sp) in new[] { (-11.0, -37.0, 0.7, 0.0), (-3.0, -41.0, 0.55, 1.7), (-14.0, -30.5, 0.5, 3.1) })
        {
            dc.PushOpacity(0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(_time * 3 + sp)));
            dc.DrawEllipse(VisorStar, null, new Point(sx, sy), sr, sr);
            dc.Pop();
        }

        dc.Pop();

        // the broom, swinging around the hands
        dc.PushTransform(new RotateTransform(_broomAngle, Pivot.X, Pivot.Y));
        dc.DrawLine(HandleOutline, BroomTop, BroomJoin);
        dc.DrawLine(HandlePen, BroomTop, BroomJoin);
        dc.DrawGeometry(BristleBrush, Outline, Bristles);
        foreach (var k in new[] { -0.75, -0.38, 0.0, 0.38, 0.75 })
        {
            dc.DrawLine(StrandPen, BroomPoint(7, k * 5), BroomPoint(18.5, k * 10));
        }

        dc.DrawGeometry(BindingBrush, Outline, BroomBinding);
        dc.Pop();

        // hands: indigo cuffs, white gloves; the near arm over the broom
        dc.DrawEllipse(CuffBrush, Outline, Rotate(BackCuff, Pivot, _broomAngle), 4.4, 4.4);
        dc.DrawEllipse(GloveBrush, Outline, backGlove, 4.4, 4.4);
        dc.DrawLine(LimbOutline, FrontShoulder, frontGlove);
        dc.DrawLine(ArmPen, FrontShoulder, frontGlove);
        dc.DrawEllipse(CuffBrush, Outline, Rotate(FrontCuff, Pivot, _broomAngle), 4.6, 4.6);
        dc.DrawEllipse(GloveBrush, Outline, frontGlove, 4.6, 4.6);

        for (var k = 0; k < 2; k++)
        {
            var a = _time * 2.2 + k * Math.PI;
            var orbiter = Rotate(new Point(2 + 31 * Math.Cos(a), -34 + 9 * Math.Sin(a)), new Point(2, -34), -15);
            dc.DrawEllipse(OrbiterGlow, null, orbiter, 4.5, 4.5);
            dc.DrawEllipse(VisorStar, null, orbiter, 1.3, 1.3);
        }

        dc.Pop();
    }

    /// <summary>A space scarf from the neck, waving behind him (more when he flies).</summary>
    private void DrawScarf(DrawingContext dc)
    {
        var amplitude = _flying || IsScanning ? 4.5 : 2.2;
        var top = new List<Point>();
        var bottom = new List<Point>();
        for (var i = 0; i <= 10; i++)
        {
            var x = 3 + i * 3.6;
            var wave = amplitude * (i / 10.0) * Math.Sin(_time * 7 - i * 0.7);
            var half = 3.2 - i * 0.15;
            var y = -16.5 - i * 0.25 + wave;
            top.Add(new Point(x, y - half));
            bottom.Add(new Point(x, y + half));
        }

        bottom.Reverse();
        dc.DrawGeometry(ScarfBrush, ScarfEdge, Polygon(top.Concat(bottom).ToArray()));
        dc.DrawEllipse(ScarfBrush, ScarfEdge, new Point(4, -15.5), 3.4, 3);
    }

    private static void DrawLeg(DrawingContext dc, Point hip, Vector leg, Pen pen, bool back)
    {
        var foot = hip + leg;
        dc.DrawLine(LegOutline, hip, foot);
        dc.DrawLine(pen, hip, foot);
        var boot = new Point(foot.X + (back ? 3 : -2), foot.Y + 3.5);
        dc.DrawRoundedRectangle(BootBrush, Outline, new Rect(boot.X - 8, boot.Y - 4.2, 16, 8.4), 3.2, 3.2);
        dc.DrawLine(SolePen, new Point(boot.X - 7, boot.Y + 3), new Point(boot.X + 7, boot.Y + 3));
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

    private static Vector Rotate(Vector v, double degrees)
    {
        var rad = degrees * Math.PI / 180;
        return new Vector(v.X * Math.Cos(rad) - v.Y * Math.Sin(rad), v.X * Math.Sin(rad) + v.Y * Math.Cos(rad));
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

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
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
