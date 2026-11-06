using Spaceman.Core.Model;

namespace Spaceman.Core.Treemap;

public readonly record struct RectD(double X, double Y, double Width, double Height);

/// <summary>A rectangle of the treemap. Containers (folders drawn with their content) come before their children.</summary>
public readonly record struct TreemapRect(Node Node, double X, double Y, double Width, double Height, int Depth, bool IsLeaf);

public sealed class TreemapOptions
{
    /// <summary>How many folder levels are drawn nested inside each other.</summary>
    public int MaxDepth { get; init; } = 6;

    /// <summary>Rectangles smaller than this (in square pixels) are not emitted.</summary>
    public double MinArea { get; init; } = 4;

    /// <summary>Gap between a folder's border and its content, in pixels.</summary>
    public double ContainerPadding { get; init; } = 2;

    /// <summary>A folder is only opened up if both sides are at least this long.</summary>
    public double MinContainerSide { get; init; } = 12;
}

/// <summary>Squarified treemap layout (Bruls, Huizing, van Wijk). Independent of any UI framework.</summary>
public static class TreemapLayout
{
    public static List<TreemapRect> Compute(Node root, double width, double height, TreemapOptions? options = null)
    {
        options ??= new TreemapOptions();
        var output = new List<TreemapRect>();
        if (width <= 0 || height <= 0)
        {
            return output;
        }

        if (!root.IsDirectory)
        {
            if (root.Size > 0)
            {
                output.Add(new TreemapRect(root, 0, 0, width, height, 0, true));
            }

            return output;
        }

        LayoutDirectory(root, new RectD(0, 0, width, height), 0, options, output);
        return output;
    }

    private static void LayoutDirectory(Node dir, RectD area, int depth, TreemapOptions options, List<TreemapRect> output)
    {
        var items = PositiveSorted(dir.Children);
        if (items.Count == 0)
        {
            return;
        }

        double total = 0;
        foreach (var item in items)
        {
            total += item.Size;
        }

        var placed = new List<(Node Node, RectD Rect)>(items.Count);
        Squarify(items, total, area, placed);

        foreach (var (node, rect) in placed)
        {
            if (rect.Width * rect.Height < options.MinArea)
            {
                continue;
            }

            var canOpen = node.IsDirectory
                          && depth < options.MaxDepth
                          && rect.Width >= options.MinContainerSide
                          && rect.Height >= options.MinContainerSide;

            if (!canOpen)
            {
                output.Add(new TreemapRect(node, rect.X, rect.Y, rect.Width, rect.Height, depth, true));
                continue;
            }

            output.Add(new TreemapRect(node, rect.X, rect.Y, rect.Width, rect.Height, depth, false));
            var pad = options.ContainerPadding;
            var inner = new RectD(rect.X + pad, rect.Y + pad, rect.Width - 2 * pad, rect.Height - 2 * pad);
            if (inner.Width > 1 && inner.Height > 1)
            {
                LayoutDirectory(node, inner, depth + 1, options, output);
            }
        }
    }

    private static List<Node> PositiveSorted(IReadOnlyList<Node> children)
    {
        var list = new List<Node>(children.Count);
        var sorted = true;
        var previous = long.MaxValue;
        foreach (var child in children)
        {
            if (child.Size <= 0)
            {
                continue;
            }

            if (child.Size > previous)
            {
                sorted = false;
            }

            previous = child.Size;
            list.Add(child);
        }

        if (!sorted)
        {
            list.Sort((a, b) => b.Size.CompareTo(a.Size));
        }

        return list;
    }

    /// <summary>Places items (sorted by size, largest first) into <paramref name="area"/> in rows with good aspect ratios.</summary>
    private static void Squarify(List<Node> items, double total, RectD area, List<(Node, RectD)> output)
    {
        var scale = area.Width * area.Height / total;
        var x = area.X;
        var y = area.Y;
        var w = area.Width;
        var h = area.Height;
        var i = 0;

        while (i < items.Count && w > 0.0001 && h > 0.0001)
        {
            var shortSide = Math.Min(w, h);
            var shortSq = shortSide * shortSide;
            var rowMax = items[i].Size * scale;
            double rowSum = 0;
            var worst = double.MaxValue;
            var j = i;

            while (j < items.Count)
            {
                var a = items[j].Size * scale;
                var newSum = rowSum + a;
                // Items are sorted descending, so the item just added is the smallest of the row.
                var newWorst = Math.Max(shortSq * rowMax / (newSum * newSum), newSum * newSum / (shortSq * a));
                if (j > i && newWorst > worst)
                {
                    break;
                }

                worst = newWorst;
                rowSum = newSum;
                j++;
            }

            if (w >= h)
            {
                // Vertical strip on the left, items stacked top to bottom.
                var stripWidth = rowSum / h;
                var cy = y;
                for (var k = i; k < j; k++)
                {
                    var itemHeight = items[k].Size * scale / stripWidth;
                    output.Add((items[k], new RectD(x, cy, stripWidth, itemHeight)));
                    cy += itemHeight;
                }

                x += stripWidth;
                w -= stripWidth;
            }
            else
            {
                // Horizontal strip on top, items placed left to right.
                var stripHeight = rowSum / w;
                var cx = x;
                for (var k = i; k < j; k++)
                {
                    var itemWidth = items[k].Size * scale / stripHeight;
                    output.Add((items[k], new RectD(cx, y, itemWidth, stripHeight)));
                    cx += itemWidth;
                }

                y += stripHeight;
                h -= stripHeight;
            }

            i = j;
        }
    }
}
