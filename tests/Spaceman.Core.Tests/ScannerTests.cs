using Spaceman.Core.Model;
using Spaceman.Core.Scanning;

namespace Spaceman.Core.Tests;

public sealed class ScannerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("spaceman-test-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private void WriteFile(string relativePath, int size)
    {
        var path = Path.Combine(_dir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    [Fact]
    public async Task Scan_AggregatesSizesAndCounts()
    {
        WriteFile("a/one.bin", 100);
        WriteFile("a/two.bin", 200);
        WriteFile("b/c/three.bin", 300);
        WriteFile("root.bin", 50);

        var result = await new DiskScanner().ScanAsync(_dir);

        Assert.Equal(650, result.Root.Size);
        Assert.Equal(4, result.Root.FileCount);
        Assert.Equal(3, result.Root.DirectoryCount);
        Assert.Empty(result.Errors);
        Assert.False(result.Cancelled);

        var a = result.Root.Children.Single(n => n.Name == "a");
        Assert.Equal(300, a.Size);
        Assert.Equal(2, a.FileCount);
    }

    [Fact]
    public async Task Scan_SortsChildrenLargestFirst()
    {
        WriteFile("small.bin", 10);
        WriteFile("big.bin", 1000);
        WriteFile("mid/x.bin", 500);

        var result = await new DiskScanner().ScanAsync(_dir);

        Assert.Equal(new[] { "big.bin", "mid", "small.bin" }, result.Root.Children.Select(n => n.Name).ToArray());
    }

    [Fact]
    public async Task Scan_BuildsFullPaths()
    {
        WriteFile("x/y/z.bin", 1);

        var result = await new DiskScanner().ScanAsync(_dir);
        var file = result.Root.Children.Single().Children.Single().Children.Single();

        Assert.Equal(Path.Combine(Path.TrimEndingDirectorySeparator(Path.GetFullPath(_dir)), "x", "y", "z.bin"), file.FullPath);
    }

    [Fact]
    public async Task Scan_CancelledBeforeStart_ReturnsPartialResult()
    {
        WriteFile("a.bin", 10);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await new DiskScanner().ScanAsync(_dir, cancellationToken: cts.Token);

        Assert.True(result.Cancelled);
    }

    [Fact]
    public async Task Scan_MissingFolder_Throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => new DiskScanner().ScanAsync(Path.Combine(_dir, "does-not-exist")));
    }

    [Fact]
    public async Task Scan_DoesNotFollowDirectorySymlinks()
    {
        WriteFile("real/x.bin", 100);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_dir, "link"), Path.Combine(_dir, "real"));
        }
        catch (Exception)
        {
            // Creating symlinks needs a privilege on some systems; nothing to test then.
            return;
        }

        var result = await new DiskScanner().ScanAsync(_dir);

        Assert.Equal(100, result.Root.Size);
        var link = result.Root.Children.Single(n => n.Name == "link");
        Assert.True(link.Flags.HasFlag(NodeFlags.ReparsePoint));
        Assert.Empty(link.Children);
    }

    [Fact]
    public void Aggregate_HandlesVeryDeepTrees()
    {
        var root = new Node("root", true, null);
        var current = root;
        for (var i = 0; i < 20000; i++)
        {
            var next = new Node("d", true, current);
            current.AddChild(next);
            current = next;
        }

        var file = new Node("f", false, current) { Size = 7 };
        current.AddChild(file);

        TreeAggregator.Aggregate(root);

        Assert.Equal(7, root.Size);
        Assert.Equal(1, root.FileCount);
        Assert.Equal(20000, root.DirectoryCount);
    }
}
