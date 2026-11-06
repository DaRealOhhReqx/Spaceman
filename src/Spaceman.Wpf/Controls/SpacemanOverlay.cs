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
    private static readonly Point Pivot = new(-3.75, 0.5);
    private static readonly Point BroomTop = new(20, -23.5);
    private static readonly Point BroomJoin = new(-28, 24.5);
    private static readonly Point BroomTip = new(-42.1, 38.6);
    private static readonly Point BackShoulder = new(13, -8.5);
    private static readonly Point FrontShoulder = new(-10, -8.5);
    private static readonly Point BackGlove = new(2, -5.5);
    private static readonly Point FrontGlove = new(-9.5, 6.5);
    private static readonly Point FrontHip = new(-5, 11.5);
    private static readonly Point BackHip = new(9, 11.5);
    private static readonly Vector FrontLeg = new(-7, 14.5);
    private static readonly Vector BackLeg = new(7, 15);

    private static readonly Color Navy = Color.FromRgb(0x12, 0x17, 0x3F);
    private static readonly Pen Outline = FrozenPen(Navy, 1.6);
    private static readonly Brush SuitBrush = Gradient(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xB4, 0xBE, 0xE4), true);
    private static readonly Brush HelmetBrush = Gradient(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xA3, 0xAE, 0xD9), true);
    private static readonly Brush GoldBrush = Gradient(Color.FromRgb(0xFF, 0xE2, 0x9A), Color.FromRgb(0xDB, 0x8C, 0x2B), false);
    private static readonly Brush GlassBrush = Gradient(Color.FromRgb(0x2A, 0x3C, 0x94), Color.FromRgb(0x06, 0x0A, 0x26), false);
    private static readonly Brush PackBrush = Gradient(Color.FromRgb(0xA9, 0xB4, 0xE0), Color.FromRgb(0x68, 0x74, 0xAC), true);
    private static readonly Brush BootBrush = Gradient(Color.FromRgb(0x9C, 0x84, 0xFF), Color.FromRgb(0x5B, 0x3F, 0xD6), true);
    private static readonly Brush PlanetBrush = Gradient(Color.FromRgb(0xFF, 0xB3, 0x5A), Color.FromRgb(0xBF, 0x3B, 0x2D), true);
    private static readonly Brush BristleBrush = Gradient(Color.FromRgb(0xFF, 0xD3, 0x5C), Color.FromRgb(0xE5, 0x78, 0x2A), false);
    private static readonly Brush GloveBrush = Solid(Color.FromRgb(0xFF, 0xB3, 0x47));
    private static readonly Brush BindingBrush = Solid(Color.FromRgb(0xC8, 0x42, 0x3A));
    private static readonly Brush BeltBrush = Solid(Color.FromRgb(0x7C, 0x5C, 0xFF));
    private static readonly Brush ShineBrush = Solid(Color.FromArgb(150, 255, 255, 255));
    private static readonly Brush FlameBrush = Frozen(new LinearGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(255, 0xFF, 0xF6, 0xC0), 0),
            new GradientStop(Color.FromArgb(230, 0xFF, 0x9A, 0x3C), 0.45),
            new GradientStop(Color.FromArgb(0, 0xFF, 0x5A, 0x1E), 1),
        },
        new Point(0.5, 0),
        new Point(0.5, 1)));

    private static readonly Pen LimbOutline = RoundPen(Navy, 12.6);
    private static readonly Pen LimbPen = RoundPen(Color.FromRgb(0xF4, 0xF6, 0xFF), 9.4);
    private static readonly Pen BackLimbPen = RoundPen(Color.FromRgb(0xC9, 0xD0, 0xEC), 9.4);
    private static readonly Pen NeckOutline = RoundPen(Navy, 10.6);
    private static readonly Pen NeckPen = RoundPen(Color.FromRgb(0x8F, 0x9B, 0xCB), 7.4);
    private static readonly Pen HandleOutline = RoundPen(Navy, 6.6);
    private static readonly Pen HandlePen = RoundPen(Color.FromRgb(0xE8, 0xB2, 0x5C), 3.8);
    private static readonly Pen StrandPen = FrozenPen(Color.FromRgb(0xCB, 0x6A, 0x24), 0.9);
    private static readonly Pen RingPen = FrozenPen(Color.FromRgb(0xF1, 0xDF, 0xAE), 1.1);

    private static readonly Geometry Torso = FrozenGeometry(new RectangleGeometry(new Rect(-16, -16.5, 32, 33), 10.5, 10.5));
    private static readonly Geometry Backpack = FrozenGeometry(new RectangleGeometry(new Rect(9, -13.5, 18, 27), 5.5, 5.5));
    private static readonly Geometry Belt = FrozenGeometry(new RectangleGeometry(new Rect(3, 7.5, 10, 5), 2, 2));
    private static readonly Geometry Helmet = FrozenGeometry(new EllipseGeometry(new Point(1, -35.5), 23, 23));
    private static readonly Geometry VisorRim = FrozenGeometry(new EllipseGeometry(new Point(-6, -33.5), 19, 16));
    private static readonly Geometry Glass = FrozenGeometry(new EllipseGeometry(new Point(-6, -33.5), 16, 13));
    private static readonly Geometry Planet = FrozenGeometry(new EllipseGeometry(new Point(3, -29.5), 4.3, 4.3));
    private static readonly Geometry PlanetRing = FrozenGeometry(new EllipseGeometry(new Point(3, -29.5), 8.5, 2.3)
    {
        Transform = new RotateTransform(-18, 3, -29.5),
    });
    private static readonly Geometry Shine = FrozenGeometry(new EllipseGeometry(new Point(-14, -39), 4.8, 2.4)
    {
        Transform = new RotateTransform(-32, -14, -39),
    });
    private static readonly Geometry Bristles = FrozenGeometry(Polygon(
        BroomPoint(4.5, -6), BroomPoint(4.5, 6), BroomPoint(20, 11.5), BroomPoint(20, -11.5)));
    private static readonly Geometry BroomBinding = FrozenGeometry(Polygon(
        BroomPoint(-0.5, -6.5), BroomPoint(-0.5, 6.5), BroomPoint(5, 6.5), BroomPoint(5, -6.5)));

    private static readonly Brush DimBrush = Solid(Color.FromArgb(150, 0x05, 0x08, 0x16));
    private static readonly Brush TitleBrush = Solid(Color.FromRgb(0xE8, 0xEC, 0xFF));
    private static readonly Brush HintBrush = Solid(Color.FromRgb(0x8F, 0x9C, 0xCB));
    private static readonly Brush FreedBrush = Solid(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush TextShadow = Solid(Color.FromArgb(200, 0, 0, 0));
    private static readonly Brush DustBrush = Solid(Color.FromRgb(0xE8, 0xDC, 0xC0));
    private static readonly Brush SparkBrush = Solid(Color.FromRgb(0xF0, 0xF6, 0xFF));
    private static readonly Pen GhostEdge = FrozenPen(Color.FromArgb(160, 0x35, 0xD0, 0xFF), 1);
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
        var dt = Math.Clamp(now - _lastTick, 0, 0.05);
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
                _pos = new Point(center.X, center.Y + Math.Sin(_time * 2 * Math.PI / 3.2) * 6 * s);
                _facing = 1;
                _tilt = 3 * Math.Sin(_time * 2 * Math.PI / 4.1);
                _broomAngle = 8 * Math.Sin(_time * 2 * Math.PI / 2.4);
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
                    SpawnDust(tip, _random.NextDouble() < 0.55 ? color : _random.NextDouble() < 0.8 ? DustBrush : SparkBrush, s, 1);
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
        return new Point(ActualWidth / 2 + 6 * s, ActualHeight / 2 - 18 * s);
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

        var figureScale = !HasMap && !IsScanning && _stage == Stage.None ? s * 1.25 : s;
        if (!HasMap && !IsScanning && _stage == Stage.None)
        {
            DrawSparkles(dc, EmptyPosition(), figureScale);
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
            var below = EmptyPosition().Y + 52 * figureScale;
            DrawCenteredText(dc, Loc.T("MapEmptyTitle"), TitleFont, 17, TitleBrush, new Point(w / 2, below), dpi);
            DrawCenteredText(dc, Loc.T("MapEmptyHint"), TextFont, 12.5, HintBrush, new Point(w / 2, below + 26), dpi);
        }

        if (_freedAge >= 0 && _freedText is { } freed)
        {
            var t = _freedAge;
            var alpha = t < 0.15 ? t / 0.15 : t > 1.8 ? Math.Max(0, (2.4 - t) / 0.6) : 1;
            dc.PushOpacity(alpha);
            var at = new Point(_freedAt.X, _freedAt.Y - 26 * t);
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
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, 0x35, 0xD0, 0xFF)), 1.6);
            dc.DrawEllipse(null, pen, center, radius, radius);
        }
    }

    private void DrawSparkles(DrawingContext dc, Point center, double s)
    {
        var spots = new[] { (-95.0, -60.0, 0.0), (90.0, -75.0, 1.3), (110.0, 10.0, 2.1), (-105.0, 20.0, 0.7) };
        foreach (var (dx, dy, phase) in spots)
        {
            var twinkle = 0.5 + 0.5 * Math.Sin(_time * 2.2 + phase * 2);
            var size = (3 + 4 * twinkle) * s;
            var at = new Point(center.X + dx * s, center.Y + dy * s);
            var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(90 + 150 * twinkle), 0xE8, 0xEC, 0xFF)), 1.2);
            dc.DrawLine(pen, new Point(at.X - size, at.Y), new Point(at.X + size, at.Y));
            dc.DrawLine(pen, new Point(at.X, at.Y - size), new Point(at.X, at.Y + size));
        }
    }

    private void DrawFigure(DrawingContext dc, double scale)
    {
        dc.PushTransform(new MatrixTransform(FigureMatrix(scale)));

        // jet flame under the backpack
        if (_flame > 0.05)
        {
            var length = (10 + 9 * _flame + 3 * Math.Sin(_time * 40)) * _flame;
            var flame = new StreamGeometry();
            using (var g = flame.Open())
            {
                g.BeginFigure(new Point(12.5, 13), true, true);
                g.BezierTo(new Point(13, 13 + length * 0.6), new Point(17, 13 + length), new Point(18, 13 + length), true, true);
                g.BezierTo(new Point(19, 13 + length), new Point(23, 13 + length * 0.6), new Point(23.5, 13), true, true);
            }

            flame.Freeze();
            dc.DrawGeometry(FlameBrush, null, flame);
        }

        var backGlove = Rotate(BackGlove, Pivot, _broomAngle);
        var frontGlove = Rotate(FrontGlove, Pivot, _broomAngle);

        // far arm, behind the body
        dc.DrawLine(LimbOutline, BackShoulder, backGlove);
        dc.DrawLine(BackLimbPen, BackShoulder, backGlove);

        dc.DrawGeometry(PackBrush, Outline, Backpack);

        // legs dangle a little while flying
        var swing = _flying || IsScanning ? 10 * Math.Sin(_time * 7) : 0;
        DrawLeg(dc, BackHip, Rotate(BackLeg, -swing), BackLimbPen, back: true);
        DrawLeg(dc, FrontHip, Rotate(FrontLeg, swing), LimbPen, back: false);

        dc.DrawGeometry(SuitBrush, Outline, Torso);
        dc.DrawGeometry(BeltBrush, null, Belt);
        dc.DrawLine(NeckOutline, new Point(-7, -13.5), new Point(9, -13.5));
        dc.DrawLine(NeckPen, new Point(-7, -13.5), new Point(9, -13.5));

        dc.DrawGeometry(HelmetBrush, Outline, Helmet);
        dc.DrawGeometry(GoldBrush, Outline, VisorRim);
        dc.DrawGeometry(GlassBrush, null, Glass);
        dc.DrawGeometry(null, RingPen, PlanetRing);
        dc.DrawGeometry(PlanetBrush, null, Planet);
        dc.DrawGeometry(ShineBrush, null, Shine);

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

        dc.DrawEllipse(GloveBrush, Outline, backGlove, 5.2, 5.2);
        dc.DrawLine(LimbOutline, FrontShoulder, frontGlove);
        dc.DrawLine(LimbPen, FrontShoulder, frontGlove);
        dc.DrawEllipse(GloveBrush, Outline, frontGlove, 5.6, 5.6);

        dc.Pop();
    }

    private static void DrawLeg(DrawingContext dc, Point hip, Vector leg, Pen pen, bool back)
    {
        var foot = hip + leg;
        dc.DrawLine(LimbOutline, hip, foot);
        dc.DrawLine(pen, hip, foot);
        var boot = new Point(foot.X + (back ? 4 : -2), foot.Y + 4);
        dc.DrawRoundedRectangle(BootBrush, Outline, new Rect(boot.X - 9, boot.Y - 4.75, 18, 9.5), 4, 4);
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
