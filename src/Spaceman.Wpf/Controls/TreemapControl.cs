using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Spaceman.Core.Analysis;
using Spaceman.Core.Model;
using Spaceman.Core.Treemap;
using Spaceman.Core.Util;

namespace Spaceman.Wpf.Controls;

public enum TreemapColorMode
{
    /// <summary>Color files by their type (images, video, ...).</summary>
    Type,

    /// <summary>Color files by their age.</summary>
    Age,

    /// <summary>Color files by their owner (needs a scan with "read owners").</summary>
    Owner,
}

/// <summary>A file rectangle that was on the map before it was deleted: what the spaceman sweeps away.</summary>
public readonly record struct SweepGhost(Rect Rect, Brush Brush, string Name, long Size);

public sealed class SweepEventArgs : EventArgs
{
    public SweepEventArgs(IReadOnlyList<SweepGhost> ghosts, long freedBytes, int fileCount)
    {
        Ghosts = ghosts;
        FreedBytes = freedBytes;
        FileCount = fileCount;
    }

    /// <summary>The deleted files that were visible, with their old place on the map (largest first).</summary>
    public IReadOnlyList<SweepGhost> Ghosts { get; }

    public long FreedBytes { get; }

    public int FileCount { get; }
}

/// <summary>
/// Draws a squarified treemap of <see cref="Root"/>. Single click selects, double click opens a folder.
/// Tiles are shaded like little cushions; hover and selection are drawn on a separate layer, so moving the
/// mouse does not redraw thousands of tiles.
/// </summary>
public sealed class TreemapControl : FrameworkElement
{
    public static readonly DependencyProperty RootProperty = DependencyProperty.Register(
        nameof(Root), typeof(Node), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((TreemapControl)d).ResetLayout()));

    public static readonly DependencyProperty SelectedNodeProperty = DependencyProperty.Register(
        nameof(SelectedNode), typeof(Node), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, (d, _) => ((TreemapControl)d).RenderHighlights()));

    public static readonly DependencyProperty HoveredNodeProperty = DependencyProperty.Register(
        nameof(HoveredNode), typeof(Node), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, (d, _) => ((TreemapControl)d).RenderHighlights()));

    public static readonly DependencyProperty ColorModeProperty = DependencyProperty.Register(
        nameof(ColorMode), typeof(TreemapColorMode), typeof(TreemapControl),
        new FrameworkPropertyMetadata(TreemapColorMode.Type, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AgeBasisProperty = DependencyProperty.Register(
        nameof(AgeBasis), typeof(AgeBasis), typeof(TreemapControl),
        new FrameworkPropertyMetadata(AgeBasis.Modified, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(TreemapControl),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((TreemapControl)d).OnRevisionChanged()));

    public static readonly DependencyProperty OwnerBrushesProperty = DependencyProperty.Register(
        nameof(OwnerBrushes), typeof(IReadOnlyDictionary<int, Brush>), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SweptNodesProperty = DependencyProperty.Register(
        nameof(SweptNodes), typeof(IReadOnlyList<Node>), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null));

    private static readonly Brush BackgroundBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x08, 0x0C, 0x24)));
    private static readonly Pen BorderPen = FrozenPen(Color.FromArgb(150, 4, 6, 20), 0.6);
    private static readonly Pen SelectionPen = FrozenPen(Colors.White, 2);
    private static readonly Pen SelectionGlowPen = FrozenPen(Color.FromArgb(150, 0x35, 0xD0, 0xFF), 5);
    private static readonly Pen HoverPen = FrozenPen(Color.FromArgb(230, 0x35, 0xD0, 0xFF), 1.6);
    private static readonly Pen HoverGlowPen = FrozenPen(Color.FromArgb(70, 0x35, 0xD0, 0xFF), 5);
    private static readonly Brush HoverFill = Frozen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)));
    private static readonly Brush LabelShadow = Frozen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)));
    private static readonly Typeface LabelFont = new("Segoe UI");

    private static readonly Dictionary<string, FileCategory> CategoryCache = new();
    private static readonly Dictionary<Color, Brush> ShadedCache = new();

    private readonly DrawingVisual _highlights = new();
    private List<TreemapRect>? _rects;
    private Dictionary<Node, TreemapRect>? _rectByNode;
    private Size _layoutSize;
    private IReadOnlyList<Node>? _consumedSweep;

    public TreemapControl()
    {
        AddVisualChild(_highlights);
    }

    public Node? Root
    {
        get => (Node?)GetValue(RootProperty);
        set => SetValue(RootProperty, value);
    }

    public Node? SelectedNode
    {
        get => (Node?)GetValue(SelectedNodeProperty);
        set => SetValue(SelectedNodeProperty, value);
    }

    public Node? HoveredNode
    {
        get => (Node?)GetValue(HoveredNodeProperty);
        set => SetValue(HoveredNodeProperty, value);
    }

    public TreemapColorMode ColorMode
    {
        get => (TreemapColorMode)GetValue(ColorModeProperty);
        set => SetValue(ColorModeProperty, value);
    }

    /// <summary>Which timestamp decides the age color (only used with <see cref="TreemapColorMode.Age"/>).</summary>
    public AgeBasis AgeBasis
    {
        get => (AgeBasis)GetValue(AgeBasisProperty);
        set => SetValue(AgeBasisProperty, value);
    }

    /// <summary>Color per owner id (only used with <see cref="TreemapColorMode.Owner"/>); owners not listed get a neutral color.</summary>
    public IReadOnlyDictionary<int, Brush>? OwnerBrushes
    {
        get => (IReadOnlyDictionary<int, Brush>?)GetValue(OwnerBrushesProperty);
        set => SetValue(OwnerBrushesProperty, value);
    }

    /// <summary>Change this number to make the treemap lay itself out again (the tree below <see cref="Root"/> was edited).</summary>
    public int Revision
    {
        get => (int)GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    /// <summary>
    /// Files that were just removed from the tree. Set it before <see cref="Revision"/> changes: the control then
    /// reports their old rectangles with <see cref="Swept"/>, so they can be swept away on screen.
    /// </summary>
    public IReadOnlyList<Node>? SweptNodes
    {
        get => (IReadOnlyList<Node>?)GetValue(SweptNodesProperty);
        set => SetValue(SweptNodesProperty, value);
    }

    public event EventHandler<Node>? NodeClicked;

    public event EventHandler<Node>? NodeActivated;

    /// <summary>Files were removed from the map (see <see cref="SweptNodes"/>).</summary>
    public event EventHandler<SweepEventArgs>? Swept;

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) =>
        index == 0 ? _highlights : throw new ArgumentOutOfRangeException(nameof(index));

    private void ResetLayout()
    {
        _rects = null;
        _rectByNode = null;
        RenderHighlights();
    }

    private void OnRevisionChanged()
    {
        // The old layout still shows the deleted files: remember where they were before laying out again.
        var swept = SweptNodes;
        if (swept is { Count: > 0 } && !ReferenceEquals(swept, _consumedSweep))
        {
            _consumedSweep = swept;
            var ghosts = new List<SweepGhost>();
            if (_rectByNode is { } old)
            {
                var colorMode = ColorMode;
                var ageBasis = AgeBasis;
                var ownerBrushes = OwnerBrushes;
                var nowUtc = DateTime.UtcNow;
                foreach (var node in swept)
                {
                    if (old.TryGetValue(node, out var r) && r.IsLeaf && r.Width >= 2 && r.Height >= 2)
                    {
                        ghosts.Add(new SweepGhost(
                            new Rect(r.X, r.Y, r.Width, r.Height),
                            BrushFor(node, colorMode, ageBasis, nowUtc, ownerBrushes),
                            node.Name,
                            node.Size));
                    }
                }
            }

            ghosts.Sort((a, b) => (b.Rect.Width * b.Rect.Height).CompareTo(a.Rect.Width * a.Rect.Height));
            Swept?.Invoke(this, new SweepEventArgs(ghosts, swept.Sum(n => n.Size), swept.Count));
        }

        ResetLayout();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _rects = null;
        _rectByNode = null;
        InvalidateVisual();
    }

    private void EnsureLayout(double width, double height)
    {
        var root = Root;
        if (root is null || width < 2 || height < 2)
        {
            _rects = null;
            _rectByNode = null;
            return;
        }

        if (_rects is not null && _layoutSize.Width == width && _layoutSize.Height == height)
        {
            return;
        }

        _rects = TreemapLayout.Compute(root, width, height);
        _layoutSize = new Size(width, height);
        _rectByNode = new Dictionary<Node, TreemapRect>(_rects.Count);
        foreach (var r in _rects)
        {
            _rectByNode[r.Node] = r;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height));

        EnsureLayout(width, height);
        if (_rects is null)
        {
            RenderHighlights();
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var colorMode = ColorMode;
        var ageBasis = AgeBasis;
        var ownerBrushes = OwnerBrushes;
        var nowUtc = DateTime.UtcNow;
        var labels = 0;

        foreach (var r in _rects)
        {
            var rect = new Rect(r.X, r.Y, r.Width, r.Height);
            if (r.IsLeaf)
            {
                dc.DrawRectangle(BrushFor(r.Node, colorMode, ageBasis, nowUtc, ownerBrushes), BorderPen, rect);
                if (labels < 400 && r.Width > 70 && r.Height > 16)
                {
                    var text = new FormattedText(
                        r.Node.Name,
                        CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight,
                        LabelFont,
                        11,
                        LabelShadow,
                        dpi)
                    {
                        MaxTextWidth = r.Width - 6,
                        MaxTextHeight = r.Height - 2,
                        Trimming = TextTrimming.CharacterEllipsis,
                    };
                    dc.DrawText(text, new Point(r.X + 4, r.Y + 2)); // soft shadow under the label
                    text.SetForegroundBrush(Brushes.White);
                    dc.DrawText(text, new Point(r.X + 3, r.Y + 1));
                    labels++;
                }
            }
            else
            {
                dc.DrawRectangle(CategoryColors.Container, BorderPen, rect);
            }
        }

        RenderHighlights();
    }

    /// <summary>Hover glow and selection frame, on their own layer above the tiles.</summary>
    private void RenderHighlights()
    {
        using var dc = _highlights.RenderOpen();
        if (_rectByNode is not { } map)
        {
            return;
        }

        if (HoveredNode is { } hovered && map.TryGetValue(hovered, out var h) && h.Width >= 3 && h.Height >= 3)
        {
            var rect = new Rect(h.X + 1, h.Y + 1, Math.Max(0, h.Width - 2), Math.Max(0, h.Height - 2));
            dc.DrawRectangle(HoverFill, HoverGlowPen, rect);
            dc.DrawRectangle(null, HoverPen, rect);
        }

        if (SelectedNode is { } selected && map.TryGetValue(selected, out var s))
        {
            var rect = new Rect(s.X + 1, s.Y + 1, Math.Max(0, s.Width - 2), Math.Max(0, s.Height - 2));
            dc.DrawRectangle(null, SelectionGlowPen, rect);
            dc.DrawRectangle(null, SelectionPen, rect);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        HoveredNode = HitTest(e.GetPosition(this));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        HoveredNode = null;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);

        // The context menu acts on the hovered node, so make sure that is the rectangle that was clicked.
        var node = HitTest(e.GetPosition(this));
        HoveredNode = node;
        if (node is not null)
        {
            NodeClicked?.Invoke(this, node);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var node = HitTest(e.GetPosition(this));
        if (node is null)
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            NodeActivated?.Invoke(this, node);
        }
        else
        {
            NodeClicked?.Invoke(this, node);
        }
    }

    private Node? HitTest(Point p)
    {
        if (_rects is null)
        {
            return null;
        }

        // Children are emitted after their container, so searching backwards finds the innermost rectangle.
        for (var i = _rects.Count - 1; i >= 0; i--)
        {
            var r = _rects[i];
            if (p.X >= r.X && p.X < r.X + r.Width && p.Y >= r.Y && p.Y < r.Y + r.Height)
            {
                return r.Node;
            }
        }

        return null;
    }

    private static Brush BrushFor(
        Node node,
        TreemapColorMode mode,
        AgeBasis ageBasis,
        DateTime nowUtc,
        IReadOnlyDictionary<int, Brush>? ownerBrushes)
    {
        if (node.IsDirectory)
        {
            return Shaded(CategoryColors.Folder);
        }

        if (mode == TreemapColorMode.Owner)
        {
            return Shaded(ownerBrushes is not null && ownerBrushes.TryGetValue(node.OwnerId, out var ownerBrush)
                ? ownerBrush
                : CategoryColors.OwnerOther);
        }

        if (mode == TreemapColorMode.Age)
        {
            return Shaded(CategoryColors.ForAge(Analyzer.BucketOf(Analyzer.DateOf(node, ageBasis), nowUtc)));
        }

        var ext = node.Extension;
        if (!CategoryCache.TryGetValue(ext, out var category))
        {
            category = FileCategories.Of(ext);
            CategoryCache[ext] = category;
        }

        return Shaded(CategoryColors.For(category));
    }

    /// <summary>A cushion look for a tile: lighter at the top left, darker at the bottom right.</summary>
    private static Brush Shaded(Brush flat)
    {
        if (flat is not SolidColorBrush solid)
        {
            return flat;
        }

        var color = solid.Color;
        if (ShadedCache.TryGetValue(color, out var shaded))
        {
            return shaded;
        }

        var gradient = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(Mix(color, Colors.White, 0.28), 0),
                new GradientStop(color, 0.45),
                new GradientStop(Mix(color, Colors.Black, 0.30), 1),
            },
        };
        gradient.Freeze();
        ShadedCache[color] = gradient;
        return gradient;
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        a.A,
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));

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
