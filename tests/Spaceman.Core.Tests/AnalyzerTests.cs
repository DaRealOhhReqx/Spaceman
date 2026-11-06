using Spaceman.Core.Analysis;
using Spaceman.Core.Export;
using Spaceman.Core.Model;
using Spaceman.Core.Util;

namespace Spaceman.Core.Tests;

public sealed class AnalyzerTests
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Builds: root/{pics/{a.jpg 500, b.png 300}, docs/{c.pdf 200, d.txt 50}, e.zip 1000, f 10}</summary>
    private static Node SampleTree(Action<Node>? tweak = null)
    {
        var root = new Node("root", true, null);
        var pics = Dir(root, "pics");
        var docs = Dir(root, "docs");
        File(pics, "a.jpg", 500, Now.AddDays(-2));
        File(pics, "b.png", 300, Now.AddMonths(-3));
        File(docs, "c.pdf", 200, Now.AddMonths(-8));
        File(docs, "d.txt", 50, Now.AddYears(-2));
        File(root, "e.zip", 1000, Now.AddYears(-5));
        File(root, "f", 10, Now.AddDays(-40));
        TreeAggregator.Aggregate(root);
        tweak?.Invoke(root);
        return root;
    }

    private static Node Dir(Node parent, string name)
    {
        var dir = new Node(name, true, parent);
        parent.AddChild(dir);
        return dir;
    }

    private static Node File(Node parent, string name, long size, DateTime modified)
    {
        var file = new Node(name, false, parent) { Size = size, Modified = modified, Created = modified, Accessed = modified };
        parent.AddChild(file);
        return file;
    }

    [Fact]
    public void LargestFiles_ReturnsTopNInOrderWithTotals()
    {
        var result = Analyzer.LargestFiles(SampleTree(), FileFilter.None, 3);

        Assert.Equal(new[] { "e.zip", "a.jpg", "b.png" }, result.Items.Select(n => n.Name).ToArray());
        Assert.Equal(6, result.TotalCount);
        Assert.Equal(2060, result.TotalSize);
    }

    [Fact]
    public void LargestFiles_LimitLargerThanFileCount_ReturnsAll()
    {
        var result = Analyzer.LargestFiles(SampleTree(), FileFilter.None, 100);

        Assert.Equal(6, result.Items.Count);
        Assert.Equal("f", result.Items[^1].Name);
    }

    [Fact]
    public void LargestFiles_RespectsScopeAndFilters()
    {
        var root = SampleTree();
        var pics = root.Children.Single(c => c.Name == "pics");

        Assert.Equal(new[] { "a.jpg", "b.png" }, Analyzer.LargestFiles(pics, FileFilter.None, 10).Items.Select(n => n.Name).ToArray());
        Assert.Equal(new[] { "e.zip", "a.jpg" }, Analyzer.LargestFiles(root, new FileFilter { MinSize = 400 }, 10).Items.Select(n => n.Name).ToArray());
        Assert.Equal(new[] { "a.jpg", "b.png" }, Analyzer.LargestFiles(root, new FileFilter { Category = FileCategory.Images }, 10).Items.Select(n => n.Name).ToArray());
        Assert.Equal(new[] { "c.pdf" }, Analyzer.LargestFiles(root, new FileFilter { Text = "C.PD" }, 10).Items.Select(n => n.Name).ToArray());
        Assert.Equal(new[] { "c.pdf", "d.txt" }, Analyzer.LargestFiles(root, new FileFilter { Text = "docs" }, 10).Items.Select(n => n.Name).ToArray());
    }

    [Fact]
    public void LargestFiles_LimitZeroStillCountsTotals()
    {
        var result = Analyzer.LargestFiles(SampleTree(), FileFilter.None, 0);

        Assert.Empty(result.Items);
        Assert.Equal(6, result.TotalCount);
    }

    [Fact]
    public void OldFiles_ListsOnlyFilesOlderThanCutoff()
    {
        var cutoff = Now.AddYears(-1);

        var result = Analyzer.OldFiles(SampleTree(), FileFilter.None, AgeBasis.Modified, cutoff, 10);

        Assert.Equal(new[] { "e.zip", "d.txt" }, result.Items.Select(n => n.Name).ToArray());
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(1050, result.TotalSize);
    }

    [Fact]
    public void OldFiles_CanSortOldestFirst_AndIgnoresUnknownDates()
    {
        var root = SampleTree(r => r.Children.Single(c => c.Name == "docs").Children.Single(c => c.Name == "d.txt").Modified = default);

        var result = Analyzer.OldFiles(root, FileFilter.None, AgeBasis.Modified, Now.AddMonths(-1), 10, oldestFirst: true);

        // d.txt has an unknown date and is skipped; oldest first: e.zip (5y), c.pdf (8 months), b.png (3 months), f (40 days)
        Assert.Equal(new[] { "e.zip", "c.pdf", "b.png", "f" }, result.Items.Select(n => n.Name).ToArray());
    }

    [Fact]
    public void OldFiles_UsesTheChosenDateBasis()
    {
        var root = SampleTree(r => r.Children.Single(c => c.Name == "e.zip").Created = Now);

        var byModified = Analyzer.OldFiles(root, FileFilter.None, AgeBasis.Modified, Now.AddYears(-1), 10);
        var byCreated = Analyzer.OldFiles(root, FileFilter.None, AgeBasis.Created, Now.AddYears(-1), 10);

        Assert.Contains(byModified.Items, n => n.Name == "e.zip");
        Assert.DoesNotContain(byCreated.Items, n => n.Name == "e.zip");
    }

    [Fact]
    public void FileTypes_GroupsByExtensionLargestFirst()
    {
        var types = Analyzer.FileTypes(SampleTree(), FileFilter.None);

        Assert.Equal(new[] { ".zip", ".jpg", ".png", ".pdf", ".txt", "" }, types.Select(t => t.Extension).ToArray());
        var zip = types[0];
        Assert.Equal(FileCategory.Archives, zip.Category);
        Assert.Equal(1, zip.Count);
        Assert.Equal(1000, zip.Size);
        Assert.Equal(FileCategory.Other, types[^1].Category);
    }

    [Fact]
    public void FileTypes_SumsFilesOfTheSameExtension()
    {
        var root = SampleTree();
        File(root, "g.JPG", 25, Now);
        TreeAggregator.Aggregate(root);

        var jpg = Analyzer.FileTypes(root, FileFilter.None).Single(t => t.Extension == ".jpg");

        Assert.Equal(2, jpg.Count);
        Assert.Equal(525, jpg.Size);
    }

    [Theory]
    [InlineData(-2, AgeBucket.Under1Month)]
    [InlineData(10, AgeBucket.Under1Month)] // future date
    [InlineData(-45, AgeBucket.Under6Months)]
    [InlineData(-250, AgeBucket.Under1Year)]
    [InlineData(-800, AgeBucket.Years1To3)]
    [InlineData(-2000, AgeBucket.Over3Years)]
    public void BucketOf_ClassifiesByAge(int daysFromNow, AgeBucket expected)
    {
        Assert.Equal(expected, Analyzer.BucketOf(Now.AddDays(daysFromNow), Now));
    }

    [Fact]
    public void BucketOf_TreatsImplausibleDatesAsUnknown()
    {
        Assert.Equal(AgeBucket.Unknown, Analyzer.BucketOf(default, Now));
        Assert.Equal(AgeBucket.Unknown, Analyzer.BucketOf(new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc), Now));
    }

    [Fact]
    public void AgeDistribution_ReturnsAllClassesInOrder()
    {
        var stats = Analyzer.AgeDistribution(SampleTree(), FileFilter.None, AgeBasis.Modified, Now);

        Assert.Equal(Enum.GetValues<AgeBucket>(), stats.Select(s => s.Bucket).ToArray());
        Assert.Equal(6, stats.Sum(s => s.Count));
        Assert.Equal(2060, stats.Sum(s => s.Size));
        Assert.Equal(1, stats.Single(s => s.Bucket == AgeBucket.Under1Month).Count);   // a.jpg
        Assert.Equal(2, stats.Single(s => s.Bucket == AgeBucket.Under6Months).Count);  // b.png, f
        Assert.Equal(1, stats.Single(s => s.Bucket == AgeBucket.Under1Year).Count);    // c.pdf
        Assert.Equal(1, stats.Single(s => s.Bucket == AgeBucket.Years1To3).Count);     // d.txt
        Assert.Equal(1, stats.Single(s => s.Bucket == AgeBucket.Over3Years).Count);    // e.zip
        Assert.Equal(0, stats.Single(s => s.Bucket == AgeBucket.Unknown).Count);
    }

    [Fact]
    public void Files_OfAFileScope_ReturnsThatFile()
    {
        var root = SampleTree();
        var file = root.Children.Single(c => c.Name == "e.zip");

        Assert.Same(file, Analyzer.Files(file).Single());
    }

    [Fact]
    public void CsvTable_WritesHeaderRowsAndQuotes()
    {
        var writer = new StringWriter();

        CsvTable.Write(writer, new[] { "A", "B" }, new[] { new[] { "1", "x;y" }, new[] { "2", "plain" } }, ';');

        Assert.Equal("A;B\r\n1;\"x;y\"\r\n2;plain\r\n", writer.ToString());
    }
}
