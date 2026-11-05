using Spaceman.Core.Model;
using Spaceman.Core.Treemap;

namespace Spaceman.Core.Tests;

public sealed class TreemapTests
{
    private static Node FlatTree(params long[] sizes)
    {
        var root = new Node("root", true, null);
        for (var i = 0; i < sizes.Length; i++)
        {
            root.AddChild(new Node("f" + i, false, root) { Size = sizes[i] });
        }

        TreeAggregator.Aggregate(root);
        return root;
    }

    [Fact]
    public void Layout_FillsTheWholeAreaWithProportionalRectangles()
    {
        var root = FlatTree(600, 600, 400, 300, 200, 200, 100);
        const double width = 600;
        const double height = 400;

        var rects = TreemapLayout.Compute(root, width, height, new TreemapOptions { MinArea = 0 });

        Assert.Equal(7, rects.Count);
        Assert.Equal(width * height, rects.Sum(r => r.Width * r.Height), 6);
        foreach (var rect in rects)
        {
            Assert.True(rect.X >= -1e-6 && rect.Y >= -1e-6);
            Assert.True(rect.X + rect.Width <= width + 1e-6);
            Assert.True(rect.Y + rect.Height <= height + 1e-6);
            Assert.Equal(rect.Node.Size / (double)root.Size * width * height, rect.Width * rect.Height, 6);
        }
    }

    [Fact]
    public void Layout_SkipsEmptyFilesAndTinyRectangles()
    {
        var root = FlatTree(1_000_000, 0, 1);

        var rects = TreemapLayout.Compute(root, 200, 100, new TreemapOptions { MinArea = 4 });

        Assert.Single(rects);
        Assert.Equal("f0", rects[0].Node.Name);
    }

    [Fact]
    public void Layout_NestsFoldersAndPutsContainersBeforeTheirChildren()
    {
        var root = new Node("root", true, null);
        var folder = new Node("folder", true, root);
        root.AddChild(folder);
        folder.AddChild(new Node("a", false, folder) { Size = 300 });
        folder.AddChild(new Node("b", false, folder) { Size = 100 });
        root.AddChild(new Node("c", false, root) { Size = 200 });
        TreeAggregator.Aggregate(root);

        var rects = TreemapLayout.Compute(root, 400, 300);

        var folderIndex = rects.FindIndex(r => r.Node == folder);
        var aIndex = rects.FindIndex(r => r.Node.Name == "a");
        Assert.True(folderIndex >= 0 && aIndex > folderIndex);
        Assert.False(rects[folderIndex].IsLeaf);
        Assert.True(rects[aIndex].IsLeaf);

        var container = rects[folderIndex];
        var child = rects[aIndex];
        Assert.True(child.X >= container.X && child.Y >= container.Y);
        Assert.True(child.X + child.Width <= container.X + container.Width + 1e-6);
        Assert.True(child.Y + child.Height <= container.Y + container.Height + 1e-6);
    }

    [Fact]
    public void Layout_EmptyOrInvalidInputGivesNoRectangles()
    {
        Assert.Empty(TreemapLayout.Compute(FlatTree(), 100, 100));
        Assert.Empty(TreemapLayout.Compute(FlatTree(10), 0, 100));
    }
}
