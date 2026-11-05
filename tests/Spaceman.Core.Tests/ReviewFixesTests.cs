using Spaceman.Core.Analysis;
using Spaceman.Core.Model;

namespace Spaceman.Core.Tests;

/// <summary>Tests for the fixes from the code review: deep trees, order after deleting, fast text search.</summary>
public sealed class ReviewFixesTests
{
    private static Node Dir(Node parent, string name)
    {
        var dir = new Node(name, true, parent);
        parent.AddChild(dir);
        return dir;
    }

    private static Node File(Node parent, string name, long size)
    {
        var file = new Node(name, false, parent) { Size = size };
        parent.AddChild(file);
        return file;
    }

    [Fact]
    public void FullPath_OfAVeryDeepTree_DoesNotOverflowTheStack()
    {
        var root = new Node(@"C:\", true, null);
        var folder = root;
        for (var i = 0; i < 50_000; i++)
        {
            folder = Dir(folder, "d");
        }

        var file = File(folder, "x.bin", 1);
        var path = file.FullPath;

        Assert.StartsWith(@"C:\d", path);
        Assert.EndsWith("x.bin", path);
        Assert.Equal(3 + 50_000 * 2 + "x.bin".Length, path.Length);
    }

    [Fact]
    public void FullPath_JoinsWithOneSeparator()
    {
        var drive = new Node(@"C:\", true, null);
        var share = new Node(@"\\server\share", true, null);
        Assert.Equal(@"C:\" + "a" + Path.DirectorySeparatorChar + "b.txt", File(Dir(drive, "a"), "b.txt", 1).FullPath);
        Assert.Equal(@"\\server\share" + Path.DirectorySeparatorChar + "c.txt", File(share, "c.txt", 1).FullPath);
        Assert.Equal(@"C:\", drive.FullPath);
    }

    [Fact]
    public void RemoveFiles_MovesAShrunkFolderToItsNewPlace()
    {
        var root = new Node("root", true, null);
        var big = Dir(root, "big");
        var huge = File(big, "huge.iso", 1000);
        File(big, "small.txt", 10);
        var middle = Dir(root, "middle");
        File(middle, "m.bin", 500);
        File(root, "loose.bin", 100);
        TreeAggregator.Aggregate(root);
        Assert.Same(big, root.Children[0]);

        TreeEditor.RemoveFiles(new[] { huge });

        Assert.Equal(new[] { "middle", "loose.bin", "big" }, root.Children.Select(c => c.Name));
        Assert.Equal(610, root.Size);
    }

    [Theory]
    [InlineData("urlaub")]       // in a folder name
    [InlineData("STRAND")]       // in the file name, other case
    [InlineData("fotos\\urlaub")] // across folders
    [InlineData(".jpg")]
    [InlineData("nothing-like-this")]
    public void Matcher_FindsTheSameFilesAsMatches(string text)
    {
        var root = new Node(@"C:\", true, null);
        var fotos = Dir(root, "Fotos");
        var urlaub = Dir(fotos, "Urlaub");
        File(urlaub, "strand1.jpg", 10);
        File(urlaub, "strand2.jpg", 20);
        File(fotos, "katze.png", 30);
        File(Dir(root, "Docs"), "strand-notizen.txt", 40);
        File(root, "readme.md", 50);
        TreeAggregator.Aggregate(root);

        var filter = new FileFilter { Text = text };
        var expected = Analyzer.Files(root).Where(filter.Matches).Select(f => f.FullPath).OrderBy(p => p).ToList();
        var actual = Analyzer.Files(root).Where(filter.CreateMatcher()).Select(f => f.FullPath).OrderBy(p => p).ToList();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Matcher_KeepsTheOtherConditions()
    {
        var root = new Node("root", true, null);
        var folder = Dir(root, "projekt");
        File(folder, "a.txt", 5);
        File(folder, "b.txt", 500);
        TreeAggregator.Aggregate(root);

        var matcher = new FileFilter { Text = "projekt", MinSize = 100 }.CreateMatcher();

        Assert.Equal(new[] { "b.txt" }, Analyzer.Files(root).Where(matcher).Select(f => f.Name));
    }
}
