using System.Runtime.InteropServices;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;

namespace Spaceman.Core.Tests;

/// <summary>A temporary folder with a "data" subfolder that tests fill with files and scan.</summary>
public abstract class TempFolderFixture : IDisposable
{
    protected string BaseDir { get; } = Directory.CreateTempSubdirectory("spaceman-p4-").FullName;

    protected string DataDir => Path.Combine(BaseDir, "data");

    protected TempFolderFixture()
    {
        Directory.CreateDirectory(DataDir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(BaseDir, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    protected static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    protected string Write(string relativePath, byte[] content, DateTime? modifiedUtc = null)
    {
        var path = Path.Combine(DataDir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        if (modifiedUtc is { } modified)
        {
            File.SetLastWriteTimeUtc(path, modified);
        }

        return path;
    }

    protected async Task<ScanResult> ScanAsync() => await new DiskScanner().ScanAsync(DataDir);

    protected static Node NodeAt(ScanResult scan, string relativePath)
    {
        var node = scan.Root;
        foreach (var part in relativePath.Split('/'))
        {
            node = node.Children.Single(c => c.Name == part);
        }

        return node;
    }

    protected static DateTime Utc(int year, int month = 1, int day = 1) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);
}

internal sealed class CountingCache : IHashCache
{
    private readonly IHashCache _inner;

    public CountingCache(IHashCache inner)
    {
        _inner = inner;
    }

    public int Hits { get; private set; }

    public int Misses { get; private set; }

    public void Reset()
    {
        Hits = 0;
        Misses = 0;
    }

    public bool TryGet(string path, long size, long modifiedTicks, string algorithm, string kind, out string hash)
    {
        var found = _inner.TryGet(path, size, modifiedTicks, algorithm, kind, out hash);
        if (found)
        {
            Hits++;
        }
        else
        {
            Misses++;
        }

        return found;
    }

    public void Store(IEnumerable<HashCacheEntry> entries) => _inner.Store(entries);
}

public sealed class DuplicateFinderTests : TempFolderFixture
{
    private static readonly DuplicateFinderOptions Everything = new() { MinSize = 1 };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newFileName, string existingFileName, IntPtr securityAttributes);

    private void WriteSample()
    {
        var a = Bytes(200 * 1024, 1);
        Write("a/x.bin", a);
        Write("b/x.bin", a);
        Write("c/y.bin", a);

        var b = Bytes(300 * 1024, 2);
        Write("b1.bin", b);
        Write("sub/b2.bin", b);

        Write("unique.bin", Bytes(200 * 1024, 3)); // same size as "a", different content

        var almost = (byte[])a.Clone();
        almost[100 * 1024] ^= 0xFF; // differs only in the middle: start and end are identical
        Write("almost.bin", almost);

        Write("empty1.bin", Array.Empty<byte>());
        Write("empty2.bin", Array.Empty<byte>());

        var tiny = Bytes(1024, 4);
        Write("t/tiny1.bin", tiny);
        Write("t/tiny2.bin", tiny);
    }

    [Fact]
    public async Task FindsGroupsOfIdenticalFiles_AndNothingElse()
    {
        WriteSample();
        var scan = await ScanAsync();

        var result = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), Everything);

        Assert.False(result.Cancelled);
        Assert.Empty(result.Errors);
        Assert.Equal(new[] { 3, 2, 2 }, result.Groups.Select(g => g.Files.Count).ToArray());
        Assert.Equal(new[] { "x.bin", "x.bin", "y.bin" }, result.Groups[0].Files.Select(f => f.Name).ToArray());
        Assert.Equal(2 * 200 * 1024 + 300 * 1024 + 1024, result.WastedBytes);
        Assert.Equal(2 * 200 * 1024, result.Groups[0].WastedBytes);
        Assert.DoesNotContain(
            result.Groups.SelectMany(g => g.Files),
            f => f.Name is "unique.bin" or "almost.bin" or "empty1.bin" or "empty2.bin");
    }

    [Fact]
    public async Task Sha256FindsTheSameGroups()
    {
        WriteSample();
        var scan = await ScanAsync();

        var fast = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), Everything);
        var sha = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), new DuplicateFinderOptions { MinSize = 1, Algorithm = HashKind.Sha256 });

        Assert.Equal(
            fast.Groups.Select(g => string.Join("|", g.Files.Select(f => f.FullPath))),
            sha.Groups.Select(g => string.Join("|", g.Files.Select(f => f.FullPath))));
        Assert.NotEqual(fast.Groups[0].Hash, sha.Groups[0].Hash);
    }

    [Fact]
    public async Task MinimumSizeIgnoresSmallFiles()
    {
        WriteSample();
        var scan = await ScanAsync();

        var result = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), new DuplicateFinderOptions { MinSize = 100 * 1024 });

        Assert.Equal(2, result.Groups.Count);
        Assert.DoesNotContain(result.Groups.SelectMany(g => g.Files), f => f.Name.StartsWith("tiny"));
    }

    [Fact]
    public async Task OnlyFilesWithEqualSizeAreRead()
    {
        // The two files differ in size, so nothing needs to be read at all.
        Write("one.bin", Bytes(300 * 1024, 1));
        Write("two.bin", Bytes(300 * 1024 + 1, 1));
        var scan = await ScanAsync();

        var result = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), Everything);

        Assert.Empty(result.Groups);
        Assert.Equal(0, result.BytesRead);
    }

    [Fact]
    public async Task FilesThatOnlyDifferInTheMiddleAreTold_ApartByTheFullHash()
    {
        var a = Bytes(500 * 1024, 5);
        var b = (byte[])a.Clone();
        b[250 * 1024] ^= 0x01;
        Write("a.bin", a);
        Write("b.bin", b);
        Write("c.bin", a);
        var scan = await ScanAsync();

        var result = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), Everything);

        var group = Assert.Single(result.Groups);
        Assert.Equal(new[] { "a.bin", "c.bin" }, group.Files.Select(f => f.Name).ToArray());
    }

    [Fact]
    public async Task CancelledSearchReturnsNoGroups()
    {
        WriteSample();
        var scan = await ScanAsync();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), Everything, cancellationToken: cts.Token);

        Assert.True(result.Cancelled);
        Assert.Empty(result.Groups);
    }

    [Fact]
    public async Task FileChangedSinceTheScan_IsReportedAndLeftOut()
    {
        var data = Bytes(200 * 1024, 1);
        Write("a.bin", data);
        Write("b.bin", data);
        var changed = Write("c.bin", data);
        var scan = await ScanAsync();
        File.AppendAllText(changed, "more");

        var result = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), Everything);

        var error = Assert.Single(result.Errors);
        Assert.EndsWith("c.bin", error.Path);
        Assert.Contains("changed", error.Message);
        Assert.Equal(2, Assert.Single(result.Groups).Files.Count);
    }

    [Fact]
    public async Task LockedFile_IsReportedAndLeftOut()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // other systems do not lock files
        }

        var data = Bytes(200 * 1024, 1);
        var locked = Write("a.bin", data);
        Write("b.bin", data);
        Write("c.bin", data);
        var scan = await ScanAsync();

        using var hold = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);
        var result = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), Everything);

        var error = Assert.Single(result.Errors);
        Assert.EndsWith("a.bin", error.Path);
        Assert.Equal(2, Assert.Single(result.Groups).Files.Count);
    }

    [Fact]
    public async Task Cache_AvoidsReadingUnchangedFilesAgain()
    {
        var data = Bytes(300 * 1024, 7);
        Write("a.bin", data);
        Write("b.bin", data);
        var third = Write("c.bin", data);
        var scan = await ScanAsync();
        using var sqlite = new SqliteHashCache(Path.Combine(BaseDir, "cache.db"));
        var cache = new CountingCache(sqlite);
        var options = new DuplicateFinderOptions { MinSize = 1, Cache = cache };

        var first = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), options);
        Assert.True(first.BytesRead > 0);
        Assert.Equal(0, cache.Hits);

        cache.Reset();
        var second = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), options);
        Assert.Equal(0, second.BytesRead); // everything came from the cache
        Assert.Equal(0, cache.Misses);
        Assert.True(cache.Hits >= 6); // three files: start/end hash and whole-file hash
        Assert.Equal(
            first.Groups.Single().Files.Select(f => f.FullPath),
            second.Groups.Single().Files.Select(f => f.FullPath));

        // Same size, different content: modification time changes, so the stored hash is not used.
        var changed = (byte[])data.Clone();
        changed[1000] ^= 0xFF;
        File.WriteAllBytes(third, changed);
        var rescan = await ScanAsync();
        cache.Reset();
        var afterChange = await DuplicateFinder.FindAsync(Analyzer.Files(rescan.Root), options);

        Assert.True(cache.Misses > 0);
        Assert.Equal(2, Assert.Single(afterChange.Groups).Files.Count);
    }

    [Fact]
    public async Task HardLinks_AreNotReportedAsDuplicates()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var original = Write("a.bin", Bytes(200 * 1024, 1));
        Assert.True(CreateHardLink(Path.Combine(DataDir, "a_link.bin"), original, IntPtr.Zero), "Could not create a hard link");

        var onlyLinks = await DuplicateFinder.FindAsync(Analyzer.Files((await ScanAsync()).Root), Everything);
        Assert.Empty(onlyLinks.Groups); // same data, no space to win

        Write("copy.bin", Bytes(200 * 1024, 1)); // a real second copy
        var withCopy = await DuplicateFinder.FindAsync(Analyzer.Files((await ScanAsync()).Root), Everything);

        var group = Assert.Single(withCopy.Groups);
        Assert.Equal(2, group.Files.Count); // one of the two hard links plus the real copy
        Assert.Contains(group.Files, f => f.Name == "copy.bin");
        Assert.Equal(200 * 1024, group.WastedBytes);
    }
}

public sealed class CleanupPlannerTests
{
    private static DateTime Utc(int year, int month = 1, int day = 1) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static Node Dir(Node parent, string name)
    {
        var dir = new Node(name, true, parent);
        parent.AddChild(dir);
        return dir;
    }

    private static Node File(Node parent, string name, DateTime modified, long size = 100, FileAttributes attributes = FileAttributes.Normal)
    {
        var file = new Node(name, false, parent) { Size = size, Modified = modified, Attributes = attributes };
        parent.AddChild(file);
        return file;
    }

    private static DuplicateGroup Group(params Node[] files) =>
        new("hash", files[0].Size, files.OrderBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase).ToList());

    private static CleanupOptions Options(KeepRule rule, string? preferred = null, params string[] protectedFolders) =>
        new() { Rule = rule, PreferredFolder = preferred, ProtectedFolders = protectedFolders };

    [Fact]
    public void Oldest_KeepsTheOldestCopy()
    {
        var root = new Node("R", true, null);
        var a = Dir(root, "a");
        var b = Dir(root, "b");
        var oldest = File(a, "x.bin", Utc(2019));
        var middle = File(b, "x.bin", Utc(2021));
        var newest = File(a, "y.bin", Utc(2024));

        var plan = CleanupPlanner.Plan(new[] { Group(oldest, middle, newest) }, Options(KeepRule.Oldest));

        var action = Assert.Single(plan.Actions);
        Assert.Same(oldest, action.Keep);
        Assert.Equal(2, action.Delete.Count);
        Assert.Contains(middle, action.Delete);
        Assert.Contains(newest, action.Delete);
        Assert.Equal(2, plan.FilesToDelete);
        Assert.Equal(200, plan.BytesToFree);
        Assert.Empty(plan.Skipped);
    }

    [Fact]
    public void Newest_KeepsTheNewestCopy()
    {
        var root = new Node("R", true, null);
        var oldest = File(Dir(root, "a"), "x.bin", Utc(2019));
        var newest = File(Dir(root, "b"), "x.bin", Utc(2024));

        var plan = CleanupPlanner.Plan(new[] { Group(oldest, newest) }, Options(KeepRule.Newest));

        var action = Assert.Single(plan.Actions);
        Assert.Same(newest, action.Keep);
        Assert.Same(oldest, Assert.Single(action.Delete));
    }

    [Fact]
    public void ShortestPath_KeepsTheCopyWithTheShortestPath()
    {
        var root = new Node("R", true, null);
        var shortPath = File(Dir(root, "a"), "x.bin", Utc(2024));
        var longPath = File(Dir(Dir(root, "much"), "deeper-folder"), "x.bin", Utc(2019));

        var plan = CleanupPlanner.Plan(new[] { Group(shortPath, longPath) }, Options(KeepRule.ShortestPath));

        Assert.Same(shortPath, Assert.Single(plan.Actions).Keep);
    }

    [Fact]
    public void EqualDates_AreDecidedByTheShorterPath_ThenAlphabetically()
    {
        var root = new Node("R", true, null);
        var same = Utc(2020);
        var withShortName = File(Dir(root, "a"), "x.bin", same);
        var withLongName = File(Dir(root, "a"), "xxxxxxxx.bin", same);
        var alsoShort = File(Dir(root, "b"), "x.bin", same);

        var plan = CleanupPlanner.Plan(new[] { Group(withLongName, alsoShort, withShortName) }, Options(KeepRule.Oldest));

        Assert.Same(withShortName, Assert.Single(plan.Actions).Keep); // shortest path "R/a/x.bin"; "R/b/x.bin" comes later
    }

    [Fact]
    public void FilesWithoutADate_AreNeverPreferredByTheDateRules()
    {
        var root = new Node("R", true, null);
        var noDate = File(Dir(root, "a"), "x.bin", default);
        var dated = File(Dir(root, "b"), "x.bin", Utc(2023));

        var oldest = CleanupPlanner.Plan(new[] { Group(noDate, dated) }, Options(KeepRule.Oldest));
        var newest = CleanupPlanner.Plan(new[] { Group(noDate, dated) }, Options(KeepRule.Newest));

        Assert.Same(dated, Assert.Single(oldest.Actions).Keep);
        Assert.Same(dated, Assert.Single(newest.Actions).Keep);
    }

    [Fact]
    public void PreferredFolder_KeepsExactlyOneCopyThere_AndSkipsGroupsWithoutOne()
    {
        var root = new Node("R", true, null);
        var master = Dir(root, "master");
        var backup = Dir(root, "backup");
        var misc = Dir(root, "misc");
        var preferred = Path.Combine("R", "master");

        var g1Master = File(master, "x.bin", Utc(2022));
        var g1Backup = File(backup, "x.bin", Utc(2018)); // older, but not in the preferred folder
        var g1Misc = File(misc, "x.bin", Utc(2020));

        var g2Backup = File(backup, "y.bin", Utc(2018));
        var g2Misc = File(misc, "y.bin", Utc(2019));

        var g3Newer = File(master, "z1.bin", Utc(2020));
        var g3Older = File(master, "z2.bin", Utc(2019));
        var g3Backup = File(backup, "z.bin", Utc(2010));

        var plan = CleanupPlanner.Plan(
            new[] { Group(g1Master, g1Backup, g1Misc), Group(g2Backup, g2Misc), Group(g3Newer, g3Older, g3Backup) },
            Options(KeepRule.PreferredFolder, preferred));

        Assert.Equal(2, plan.Actions.Count);
        var first = plan.Actions.Single(a => a.Keep == g1Master);
        Assert.Equal(2, first.Delete.Count);
        Assert.Contains(g1Backup, first.Delete);
        Assert.Contains(g1Misc, first.Delete);

        var third = plan.Actions.Single(a => a.Keep == g3Older); // oldest copy inside the preferred folder
        Assert.Contains(g3Newer, third.Delete);
        Assert.Contains(g3Backup, third.Delete);

        var skipped = Assert.Single(plan.Skipped);
        Assert.Equal(SkipReason.NoCopyInPreferredFolder, skipped.Reason);
    }

    [Fact]
    public void PreferredFolderRule_WithoutAFolder_ChangesNothing()
    {
        var root = new Node("R", true, null);
        var group = Group(File(Dir(root, "a"), "x.bin", Utc(2020)), File(Dir(root, "b"), "x.bin", Utc(2021)));

        var plan = CleanupPlanner.Plan(new[] { group }, Options(KeepRule.PreferredFolder, preferred: null));

        Assert.Empty(plan.Actions);
        Assert.Equal(SkipReason.NoCopyInPreferredFolder, Assert.Single(plan.Skipped).Reason);
    }

    [Fact]
    public void ProtectedCopy_IsKeptEvenIfAnotherCopyIsOlder()
    {
        var root = new Node("R", true, null);
        var system = File(Dir(root, "Windows"), "x.dll", Utc(2024));
        var userOld = File(Dir(root, "user"), "x.dll", Utc(2019));
        var userNew = File(Dir(root, "user2"), "x.dll", Utc(2022));

        var plan = CleanupPlanner.Plan(
            new[] { Group(system, userOld, userNew) },
            Options(KeepRule.Oldest, null, Path.Combine("R", "Windows")));

        var action = Assert.Single(plan.Actions);
        Assert.Same(system, action.Keep);
        Assert.Equal(2, action.Delete.Count);
        Assert.DoesNotContain(system, action.Delete);
    }

    [Fact]
    public void ProtectedCopies_AreNeverInTheDeleteList_AndAreReportedAsUntouched()
    {
        var root = new Node("R", true, null);
        var protectedFolder = Dir(root, "keep");
        var p1 = File(protectedFolder, "a.bin", Utc(2020));
        var p2 = File(protectedFolder, "b.bin", Utc(2021));
        var normal = File(Dir(root, "other"), "a.bin", Utc(2018));

        var plan = CleanupPlanner.Plan(
            new[] { Group(p1, p2, normal) },
            Options(KeepRule.Oldest, null, Path.Combine("R", "keep")));

        var action = Assert.Single(plan.Actions);
        Assert.Same(p1, action.Keep);
        Assert.Same(normal, Assert.Single(action.Delete));
        Assert.Same(p2, Assert.Single(action.Untouched));
    }

    [Fact]
    public void GroupWhereEveryCopyIsProtected_IsSkipped()
    {
        var root = new Node("R", true, null);
        var folder = Dir(root, "Windows");
        var group = Group(File(folder, "a.dll", Utc(2020)), File(folder, "b.dll", Utc(2021)));

        var plan = CleanupPlanner.Plan(new[] { group }, Options(KeepRule.Oldest, null, Path.Combine("R", "Windows")));

        Assert.Empty(plan.Actions);
        Assert.Equal(SkipReason.AllCopiesProtected, Assert.Single(plan.Skipped).Reason);
    }

    [Fact]
    public void SystemFiles_CountAsProtected()
    {
        var root = new Node("R", true, null);
        var system = File(Dir(root, "a"), "x.bin", Utc(2024), attributes: FileAttributes.System);
        var normal = File(Dir(root, "b"), "x.bin", Utc(2019));

        var plan = CleanupPlanner.Plan(new[] { Group(system, normal) }, Options(KeepRule.Oldest));

        var action = Assert.Single(plan.Actions);
        Assert.Same(system, action.Keep);
        Assert.Same(normal, Assert.Single(action.Delete));
    }

    [Fact]
    public void Plans_AlwaysLeaveACopyAndNeverDeleteProtectedFiles()
    {
        var random = new Random(12345);
        var root = new Node("R", true, null);
        var folders = Enumerable.Range(0, 6).Select(i => Dir(root, "f" + i)).ToList();
        var protectedFolder = Path.Combine("R", "f0");

        for (var g = 0; g < 300; g++)
        {
            var count = random.Next(2, 7);
            var files = Enumerable.Range(0, count)
                .Select(i => File(
                    folders[random.Next(folders.Count)],
                    $"g{g}_{i}.bin",
                    Utc(2000 + random.Next(0, 25), 1 + random.Next(0, 12), 1 + random.Next(0, 28)),
                    10 + g))
                .ToArray();
            var group = Group(files);

            foreach (var rule in Enum.GetValues<KeepRule>())
            {
                var plan = CleanupPlanner.Plan(new[] { group }, Options(rule, Path.Combine("R", "f1"), protectedFolder));
                foreach (var action in plan.Actions)
                {
                    Assert.Contains(action.Keep, group.Files);
                    Assert.DoesNotContain(action.Keep, action.Delete);
                    Assert.NotEmpty(action.Delete);
                    Assert.True(group.Files.Count - action.Delete.Count >= 1, "No copy would be left");
                    Assert.All(action.Delete, d =>
                    {
                        Assert.Contains(d, group.Files);
                        Assert.False(ProtectedPaths.IsUnder(d.FullPath, protectedFolder), "A protected file would be deleted");
                    });
                    Assert.DoesNotContain(action.Untouched, u => action.Delete.Contains(u));
                    Assert.DoesNotContain(action.Keep, action.Untouched);
                }
            }
        }
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\x.dll", @"C:\Windows", true)]
    [InlineData(@"C:\windows", @"C:\Windows\", true)]
    [InlineData(@"C:\WindowsOld\x", @"C:\Windows", false)]
    [InlineData(@"C:\Users\me\x", @"C:\", true)]
    [InlineData(@"D:\x", @"C:\", false)]
    [InlineData("/usr/lib/x", "/usr", true)]
    [InlineData("/usr2/x", "/usr", false)]
    [InlineData(@"C:\a\b", "", false)]
    public void IsUnder_ComparesFoldersByWholeSegments(string path, string folder, bool expected)
    {
        Assert.Equal(expected, ProtectedPaths.IsUnder(path, folder));
    }

    [Fact]
    public void IsProtected_RecognizesRecycleBinAndSystemFiles()
    {
        var none = Array.Empty<string>();

        Assert.True(ProtectedPaths.IsProtected(@"C:\$Recycle.Bin\S-1\x", FileAttributes.Normal, none));
        Assert.True(ProtectedPaths.IsProtected(@"C:\System Volume Information\x", FileAttributes.Normal, none));
        Assert.True(ProtectedPaths.IsProtected(@"C:\x", FileAttributes.System | FileAttributes.Hidden, none));
        Assert.False(ProtectedPaths.IsProtected(@"C:\Users\me\x", FileAttributes.Normal, none));
    }

    [Fact]
    public void DefaultProtectedFolders_IncludeTheWindowsFolderOnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var defaults = ProtectedPaths.Default();

        Assert.Contains(defaults, f => ProtectedPaths.IsUnder(Path.Combine(Environment.SystemDirectory, "notepad.exe"), f));
        Assert.Contains(defaults, f => ProtectedPaths.IsUnder(@"C:\Program Files\App\x.dll", f));
    }
}

internal sealed class SyncProgress<T> : IProgress<T>
{
    private readonly Action<T> _handler;

    public SyncProgress(Action<T> handler)
    {
        _handler = handler;
    }

    public void Report(T value) => _handler(value);
}

internal sealed class RecordingRemover : IFileRemover
{
    public List<(string Path, bool Recycle)> Calls { get; } = new();

    public Func<string, Exception?>? Failure { get; set; }

    public void Remove(string path, bool toRecycleBin)
    {
        if (Failure?.Invoke(path) is { } failure)
        {
            throw failure;
        }

        Calls.Add((path, toRecycleBin));
        File.Delete(path); // the tests use temporary files only
    }
}

public sealed class CleanupExecutorTests : TempFolderFixture
{
    private static readonly byte[] Content = Bytes(150 * 1024, 11);

    /// <summary>Three identical files; "a/old.bin" is the oldest and stays under the default rule.</summary>
    private void WriteThreeCopies()
    {
        Write("a/old.bin", Content, Utc(2020));
        Write("b/mid.bin", Content, Utc(2021));
        Write("c/new.bin", Content, Utc(2022));
    }

    private async Task<(ScanResult Scan, CleanupPlan Plan)> PlanAsync(KeepRule rule = KeepRule.Oldest)
    {
        var scan = await ScanAsync();
        var found = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), new DuplicateFinderOptions { MinSize = 1 });
        var plan = CleanupPlanner.Plan(found.Groups, new CleanupOptions { Rule = rule, ProtectedFolders = Array.Empty<string>() });
        return (scan, plan);
    }

    private static CleanupExecutor Executor(IFileRemover remover, bool network = false) =>
        new(remover, _ => network);

    private string PathOf(string relative) => Path.Combine(DataDir, relative.Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public async Task DeletesAllCopiesExceptTheKeptOne()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        var remover = new RecordingRemover();

        var report = Executor(remover).Execute(plan, toRecycleBin: false);

        Assert.Equal(2, report.DeletedCount);
        Assert.Equal(0, report.FailedCount + report.SkippedCount);
        Assert.Equal(2 * Content.Length, report.FreedBytes);
        Assert.Equal(2, report.RemovedNodes.Count);
        Assert.True(File.Exists(PathOf("a/old.bin")));
        Assert.False(File.Exists(PathOf("b/mid.bin")));
        Assert.False(File.Exists(PathOf("c/new.bin")));
        Assert.All(report.Entries, e => Assert.Equal(CleanupOutcome.Deleted, e.Outcome));
        Assert.All(report.Entries, e => Assert.Equal(PathOf("a/old.bin"), e.KeptCopy));
    }

    [Fact]
    public async Task RecycleBinModeIsPassedToTheRemover()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        var remover = new RecordingRemover();

        var report = Executor(remover).Execute(plan, toRecycleBin: true);

        Assert.All(report.Entries, e => Assert.Equal(CleanupOutcome.Recycled, e.Outcome));
        Assert.All(remover.Calls, c => Assert.True(c.Recycle));
    }

    [Fact]
    public async Task ContentThatDiffersFromTheKeptCopy_IsNotDeleted_EvenIfSizeAndDateLookTheSame()
    {
        WriteThreeCopies();
        var (scan, plan) = await PlanAsync();
        var middlePath = PathOf("b/mid.bin");
        var changed = (byte[])Content.Clone();
        changed[^1] ^= 0xFF;
        File.WriteAllBytes(middlePath, changed);
        File.SetLastWriteTimeUtc(middlePath, NodeAt(scan, "b/mid.bin").Modified); // look unchanged from outside
        var remover = new RecordingRemover();

        var report = Executor(remover).Execute(plan, toRecycleBin: false);

        var skipped = Assert.Single(report.Entries, e => e.Outcome == CleanupOutcome.SkippedChanged);
        Assert.Equal(middlePath, skipped.Path);
        Assert.Contains("differs", skipped.Message);
        Assert.True(File.Exists(middlePath));
        Assert.False(File.Exists(PathOf("c/new.bin")));
        Assert.Equal(1, report.DeletedCount);
    }

    [Fact]
    public async Task FileThatChangedSinceTheScan_IsSkipped()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        File.AppendAllText(PathOf("c/new.bin"), "edited after the scan");
        var remover = new RecordingRemover();

        var report = Executor(remover).Execute(plan, toRecycleBin: false);

        var skipped = Assert.Single(report.Entries, e => e.Outcome == CleanupOutcome.SkippedChanged);
        Assert.EndsWith("new.bin", skipped.Path);
        Assert.True(File.Exists(PathOf("c/new.bin")));
        Assert.False(File.Exists(PathOf("b/mid.bin")));
    }

    [Fact]
    public async Task FileThatDisappearedSinceTheScan_IsSkipped()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        File.Delete(PathOf("b/mid.bin"));

        var report = Executor(new RecordingRemover()).Execute(plan, toRecycleBin: false);

        Assert.Contains(report.Entries, e => e.Outcome == CleanupOutcome.SkippedMissing && e.Path.EndsWith("mid.bin"));
        Assert.Equal(1, report.DeletedCount);
    }

    [Fact]
    public async Task IfTheKeptCopyIsGone_NothingIsDeleted()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        File.Delete(PathOf("a/old.bin"));
        var remover = new RecordingRemover();

        var report = Executor(remover).Execute(plan, toRecycleBin: false);

        Assert.Empty(remover.Calls);
        Assert.Equal(0, report.DeletedCount);
        Assert.Equal(2, report.SkippedCount);
        Assert.All(report.Entries, e => Assert.StartsWith("Kept copy", e.Message));
        Assert.True(File.Exists(PathOf("b/mid.bin")));
        Assert.True(File.Exists(PathOf("c/new.bin")));
    }

    [Fact]
    public async Task IfTheKeptCopyWasChanged_NothingIsDeleted()
    {
        WriteThreeCopies();
        var (scan, plan) = await PlanAsync();
        var keeperPath = PathOf("a/old.bin");
        var changed = (byte[])Content.Clone();
        changed[0] ^= 0xFF;
        File.WriteAllBytes(keeperPath, changed);
        File.SetLastWriteTimeUtc(keeperPath, NodeAt(scan, "a/old.bin").Modified);
        var remover = new RecordingRemover();

        var report = Executor(remover).Execute(plan, toRecycleBin: false);

        Assert.Empty(remover.Calls);
        Assert.All(report.Entries, e => Assert.Equal(CleanupOutcome.SkippedChanged, e.Outcome));
    }

    [Fact]
    public async Task NetworkFile_IsNotSentToTheRecycleBin_ButCanBeDeletedPermanently()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        var remover = new RecordingRemover();

        var recycled = Executor(remover, network: true).Execute(plan, toRecycleBin: true);

        Assert.All(recycled.Entries, e => Assert.Equal(CleanupOutcome.Failed, e.Outcome));
        Assert.All(recycled.Entries, e => Assert.Contains("recycle bin", e.Message));
        Assert.Empty(remover.Calls);
        Assert.True(File.Exists(PathOf("b/mid.bin")));

        var permanent = Executor(remover, network: true).Execute(plan, toRecycleBin: false);

        Assert.All(permanent.Entries, e => Assert.Equal(CleanupOutcome.Deleted, e.Outcome));
    }

    [Fact]
    public async Task AFailingFile_IsReported_AndTheRestContinues()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        var remover = new RecordingRemover
        {
            Failure = path => path.EndsWith("mid.bin") ? new UnauthorizedAccessException("Access denied") : null,
        };

        var report = Executor(remover).Execute(plan, toRecycleBin: false);

        var failed = Assert.Single(report.Entries, e => e.Outcome == CleanupOutcome.Failed);
        Assert.Equal("Access denied", failed.Message);
        Assert.Equal(1, report.DeletedCount);
        Assert.True(File.Exists(PathOf("b/mid.bin")));
        Assert.False(File.Exists(PathOf("c/new.bin")));
    }

    [Fact]
    public async Task Cancel_StopsBeforeTheNextFile()
    {
        Write("a/old.bin", Content, Utc(2020));
        Write("b/f1.bin", Content, Utc(2021));
        Write("c/f2.bin", Content, Utc(2022));
        Write("d/f3.bin", Content, Utc(2023));
        var (_, plan) = await PlanAsync();
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<CleanupProgress>(p =>
        {
            if (p.Done == 1)
            {
                cts.Cancel();
            }
        });

        var report = Executor(new RecordingRemover()).Execute(plan, toRecycleBin: false, progress, cts.Token);

        Assert.True(report.Cancelled);
        Assert.Equal(2, report.Entries.Count);
        Assert.True(File.Exists(PathOf("a/old.bin")));
        Assert.True(File.Exists(PathOf("d/f3.bin")));
    }

    [Fact]
    public async Task EveryGroupKeepsAtLeastOneCopy()
    {
        Write("g1/a.bin", Content, Utc(2020));
        Write("g1/b.bin", Content, Utc(2021));
        var other = Bytes(150 * 1024, 12);
        Write("g2/a.bin", other, Utc(2020));
        Write("g2/b.bin", other, Utc(2021));
        Write("g2/c.bin", other, Utc(2022));
        var (_, plan) = await PlanAsync(KeepRule.Newest);

        Executor(new RecordingRemover()).Execute(plan, toRecycleBin: false);

        Assert.Equal(1, Directory.GetFiles(Path.Combine(DataDir, "g1")).Length);
        Assert.Equal(1, Directory.GetFiles(Path.Combine(DataDir, "g2")).Length);
    }

    [Fact]
    public async Task LogListsEveryFileWithItsResult()
    {
        WriteThreeCopies();
        var (_, plan) = await PlanAsync();
        File.Delete(PathOf("b/mid.bin"));
        var report = Executor(new RecordingRemover()).Execute(plan, toRecycleBin: false);

        var writer = new StringWriter();
        CleanupLog.Write(writer, report, ';');
        var lines = writer.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(3, lines.Length); // header + two files
        Assert.StartsWith("Time;Result;Path;", lines[0]);
        Assert.Contains(lines, l => l.Contains(";SkippedMissing;"));
        Assert.Contains(lines, l => l.Contains(";Deleted;"));
    }

    [Fact]
    public void FileComparer_DetectsDifferencesAnywhereInTheFile()
    {
        var a = Write("one.bin", Content);
        var same = Write("two.bin", Content);
        var lastByte = (byte[])Content.Clone();
        lastByte[^1] ^= 1;
        var differentEnd = Write("three.bin", lastByte);
        var shorter = Write("four.bin", Content[..^1]);
        var empty1 = Write("e1.bin", Array.Empty<byte>());
        var empty2 = Write("e2.bin", Array.Empty<byte>());

        Assert.True(FileComparer.AreEqual(a, same));
        Assert.False(FileComparer.AreEqual(a, differentEnd));
        Assert.False(FileComparer.AreEqual(a, shorter));
        Assert.True(FileComparer.AreEqual(empty1, empty2));
    }
}

public sealed class TreeEditorTests
{
    private static Node Tree(out Node sub, out Node a, out Node b, out Node c)
    {
        var root = new Node("R", true, null);
        sub = new Node("sub", true, root);
        root.AddChild(sub);
        a = new Node("a.bin", false, root) { Size = 100 };
        b = new Node("b.bin", false, sub) { Size = 40 };
        c = new Node("c.bin", false, sub) { Size = 10 };
        root.AddChild(a);
        sub.AddChild(b);
        sub.AddChild(c);
        TreeAggregator.Aggregate(root);
        return root;
    }

    [Fact]
    public void RemoveFiles_SubtractsSizeAndCountUpTheWholeChain()
    {
        var root = Tree(out var sub, out var a, out var b, out var c);

        var removed = TreeEditor.RemoveFiles(new[] { b, a });

        Assert.Equal(2, removed);
        Assert.Equal(10, root.Size);
        Assert.Equal(1, root.FileCount);
        Assert.Equal(10, sub.Size);
        Assert.Equal(1, sub.FileCount);
        Assert.Same(c, Assert.Single(sub.Children));
        Assert.Single(root.Children); // only "sub" is left
    }

    [Fact]
    public void RemoveFiles_IgnoresFilesThatAreAlreadyGone_AndFolders()
    {
        var root = Tree(out var sub, out var a, out _, out _);

        Assert.Equal(1, TreeEditor.RemoveFiles(new[] { a }));
        Assert.Equal(0, TreeEditor.RemoveFiles(new[] { a })); // second time: nothing to remove, nothing subtracted
        Assert.Equal(0, TreeEditor.RemoveFiles(new[] { sub }));
        Assert.Equal(50, root.Size);
        Assert.Equal(2, root.FileCount);
    }
}

/// <summary>Real deletion on Windows, with temporary files only.</summary>
public sealed class WindowsDeletionTests : TempFolderFixture
{
    [Fact]
    public void RecycleBin_MovesAFileAway()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Write("to-recycle.txt", Bytes(100, 1));

        new WindowsFileRemover().Remove(path, toRecycleBin: true);

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void PermanentDelete_RemovesAFile()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Write("to-delete.txt", Bytes(100, 1));

        new WindowsFileRemover().Remove(path, toRecycleBin: false);

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void RecycleBin_RefusesAMissingFileInsteadOfPretendingSuccess()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.ThrowsAny<IOException>(() => RecycleBin.Delete(Path.Combine(DataDir, "does-not-exist.txt")));
    }

    [Fact]
    public async Task EndToEnd_DuplicatesAreRemovedAndTheOldestCopyStays()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var data = Bytes(200 * 1024, 3);
        Write("a/keep.bin", data, Utc(2018));
        Write("b/dup1.bin", data, Utc(2020));
        Write("c/dup2.bin", data, Utc(2022));
        var scan = await ScanAsync();
        var found = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), new DuplicateFinderOptions { MinSize = 1 });
        var plan = CleanupPlanner.Plan(found.Groups, new CleanupOptions { ProtectedFolders = Array.Empty<string>() });

        var report = new CleanupExecutor(new WindowsFileRemover()).Execute(plan, toRecycleBin: false);

        Assert.Equal(2, report.DeletedCount);
        Assert.True(File.Exists(Path.Combine(DataDir, "a", "keep.bin")));
        Assert.False(File.Exists(Path.Combine(DataDir, "b", "dup1.bin")));
        Assert.False(File.Exists(Path.Combine(DataDir, "c", "dup2.bin")));

        TreeEditor.RemoveFiles(report.RemovedNodes);
        Assert.Equal(data.Length, scan.Root.Size);
        Assert.Equal(1, scan.Root.FileCount);
    }
}
