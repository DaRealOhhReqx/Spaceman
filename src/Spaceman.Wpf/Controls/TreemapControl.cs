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

/// <summary>Draws a squarified treemap of <see cref="Root"/>. Single click selects, double click opens a folder.</summary>
public sealed class TreemapControl : FrameworkElement
{
    public static readonly DependencyProperty RootProperty = DependencyProperty.Register(
        nameof(Root), typeof(Node), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((TreemapControl)d).ResetLayout()));

    public static readonly DependencyProperty SelectedNodeProperty = DependencyProperty.Register(
        nameof(SelectedNode), typeof(Node), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HoveredNodeProperty = DependencyProperty.Register(
        nameof(HoveredNode), typeof(Node), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty ColorModeProperty = DependencyProperty.Register(
        nameof(ColorMode), typeof(TreemapColorMode), typeof(TreemapControl),
        new FrameworkPropertyMetadata(TreemapColorMode.Type, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AgeBasisProperty = DependencyProperty.Register(
        nameof(AgeBasis), typeof(AgeBasis), typeof(TreemapControl),
        new FrameworkPropertyMetadata(AgeBasis.Modified, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(TreemapControl),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((TreemapControl)d).ResetLayout()));

    public static readonly DependencyProperty OwnerBrushesProperty = DependencyProperty.Register(
        nameof(OwnerBrushes), typeof(IReadOnlyDictionary<int, Brush>), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush BackgroundBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x08, 0x0C, 0x24)));
    private static readonly Pen BorderPen = FrozenPen(Color.FromArgb(150, 4, 6, 20), 0.6);
    private static readonly Pen SelectionPen = FrozenPen(Colors.White, 2);
    private static readonly Typeface LabelFont = new("Segoe UI");

    private static readonly Dictionary<string, FileCategory> CategoryCache = new();

    private List<TreemapRect>? _rects;
    private Size _layoutSize;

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

    public event EventHandler<Node>? NodeClicked;

    public event EventHandler<Node>? NodeActivated;

    private void ResetLayout() => _rects = null;

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _rects = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height));

        var root = Root;
        if (root is null || width < 2 || height < 2)
        {
            return;
        }

        if (_rects is null || _layoutSize.Width != width || _layoutSize.Height != height)
        {
            _rects = TreemapLayout.Compute(root, width, height);
            _layoutSize = new Size(width, height);
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var colorMode = ColorMode;
        var ageBasis = AgeBasis;
        var ownerBrushes = OwnerBrushes;
        var nowUtc = DateTime.UtcNow;
        var labels = 0;
        Rect? selected = null;
        var selectedNode = SelectedNode;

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
                        Brushes.White,
                        dpi)
                    {
                        MaxTextWidth = r.Width - 6,
                        MaxTextHeight = r.Height - 2,
                        Trimming = TextTrimming.CharacterEllipsis,
                    };
                    dc.DrawText(text, new Point(r.X + 3, r.Y + 1));
                    labels++;
                }
            }
            else
            {
                dc.DrawRectangle(CategoryColors.Container, BorderPen, rect);
            }

            if (selectedNode is not null && ReferenceEquals(r.Node, selectedNode))
            {
                selected = rect;
            }
        }

        if (selected is { } s)
        {
            dc.DrawRectangle(null, SelectionPen, new Rect(s.X + 1, s.Y + 1, Math.Max(0, s.Width - 2), Math.Max(0, s.Height - 2)));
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
            return CategoryColors.Folder;
        }

        if (mode == TreemapColorMode.Owner)
        {
            return ownerBrushes is not null && ownerBrushes.TryGetValue(node.OwnerId, out var ownerBrush)
                ? ownerBrush
                : CategoryColors.OwnerOther;
        }

        if (mode == TreemapColorMode.Age)
        {
            return CategoryColors.ForAge(Analyzer.BucketOf(Analyzer.DateOf(node, ageBasis), nowUtc));
        }

        var ext = node.Extension;
        if (!CategoryCache.TryGetValue(ext, out var category))
        {
            category = FileCategories.Of(ext);
            CategoryCache[ext] = category;
        }

        return CategoryColors.For(category);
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
