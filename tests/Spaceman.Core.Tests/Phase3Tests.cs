using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Spaceman.Core.Analysis;
using Spaceman.Core.Model;
using Spaceman.Core.Network;
using Spaceman.Core.Scanning;
using Spaceman.Core.Storage;

namespace Spaceman.Core.Tests;

/// <summary>A directory listing from memory, which can fail on demand (also half-way through a folder).</summary>
internal sealed class FakeLister : IDirectoryLister
{
    private sealed class Failure
    {
        public required Exception Exception { get; init; }
        public int AfterEntries { get; init; }
        public int TimesLeft { get; set; }
    }

    private static readonly DateTime Stamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly Dictionary<string, List<ScanEntry>> _dirs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Failure> _failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public ConcurrentDictionary<string, int> CallsPerPath { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static ScanEntry File(string name, long size) =>
        new(name, false, size, FileAttributes.Normal, Stamp, Stamp, Stamp);

    public static ScanEntry Dir(string name) =>
        new(name, true, 0, FileAttributes.Directory, Stamp, Stamp, Stamp);

    public FakeLister Add(string path, params ScanEntry[] entries)
    {
        _dirs[path] = entries.ToList();
        return this;
    }

    /// <summary>Listing <paramref name="path"/> throws <paramref name="exception"/> the next <paramref name="times"/> times, after <paramref name="afterEntries"/> entries were returned.</summary>
    public FakeLister FailListing(string path, Exception exception, int times, int afterEntries = 0)
    {
        _failures[path] = new Failure { Exception = exception, TimesLeft = times, AfterEntries = afterEntries };
        return this;
    }

    public IEnumerable<ScanEntry> List(string path)
    {
        CallsPerPath.AddOrUpdate(path, 1, (_, count) => count + 1);
        return Enumerate(path);
    }

    private IEnumerable<ScanEntry> Enumerate(string path)
    {
        var entries = _dirs.TryGetValue(path, out var list) ? list : new List<ScanEntry>();

        Failure? failure = null;
        lock (_lock)
        {
            if (_failures.TryGetValue(path, out var candidate) && candidate.TimesLeft > 0)
            {
                candidate.TimesLeft--;
                failure = candidate;
            }
        }

        var returned = 0;
        foreach (var entry in entries)
        {
            if (failure is not null && returned == failure.AfterEntries)
            {
                throw failure.Exception;
            }

            returned++;
            yield return entry;
        }

        if (failure is not null)
        {
            throw failure.Exception;
        }
    }
}

internal sealed class FakeOwnerProvider : IOwnerProvider
{
    public string? GetOwnerSid(string path, bool isDirectory)
    {
        var name = Path.GetFileName(path);
        if (name == "unreadable.bin")
        {
            return null;
        }

        return name.StartsWith('a') ? "S-1-5-21-1" : "S-1-5-21-2";
    }

    public string ResolveName(string sid) => sid == "S-1-5-21-1" ? @"DOM\alice" : @"DOM\bob";
}

public sealed class RetryTests : IDisposable
{
    private static readonly IOException NetworkDropped = new("connection dropped", unchecked((int)0x80070040));
    private readonly string _root = Path.TrimEndingDirectorySeparator(Directory.CreateTempSubdirectory("spaceman-test-").FullName);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private static readonly ScanOptions Fast = new() { RetryAttempts = 3, RetryDelay = TimeSpan.FromMilliseconds(1) };

    [Fact]
    public async Task TransientNetworkError_IsRetriedAndTheFolderIsCompleteAfterwards()
    {
        var share = Path.Combine(_root, "share");
        var lister = new FakeLister()
            .Add(_root, FakeLister.Dir("share"), FakeLister.File("a.bin", 10))
            .Add(share, FakeLister.File("b.bin", 20), FakeLister.File("c.bin", 30))
            .FailListing(share, NetworkDropped, times: 2);

        var result = await new DiskScanner(lister).ScanAsync(_root, Fast);

        Assert.Empty(result.Errors);
        Assert.Equal(60, result.Root.Size);
        Assert.Equal(3, result.Root.FileCount);
        Assert.Equal(2, result.Retries);
        Assert.Equal(3, lister.CallsPerPath[share]);
    }

    [Fact]
    public async Task ConnectionLostHalfWay_DoesNotCountEntriesTwice()
    {
        var lister = new FakeLister()
            .Add(_root, FakeLister.File("x.bin", 1), FakeLister.File("y.bin", 2), FakeLister.File("z.bin", 4))
            .FailListing(_root, NetworkDropped, times: 1, afterEntries: 2);

        var result = await new DiskScanner(lister).ScanAsync(_root, Fast);

        Assert.Empty(result.Errors);
        Assert.Equal(3, result.Root.Children.Count);
        Assert.Equal(7, result.Root.Size);
        Assert.Equal(3, result.Root.FileCount);
    }

    [Fact]
    public async Task PersistentNetworkError_GivesUpAfterTheConfiguredAttemptsAndKeepsWhatWasRead()
    {
        var share = Path.Combine(_root, "share");
        var lister = new FakeLister()
            .Add(_root, FakeLister.Dir("share"))
            .Add(share, FakeLister.File("b.bin", 20), FakeLister.File("c.bin", 30))
            .FailListing(share, NetworkDropped, times: 100, afterEntries: 1);

        var result = await new DiskScanner(lister).ScanAsync(_root, Fast);

        Assert.Equal(4, lister.CallsPerPath[share]); // first try + 3 retries
        var error = Assert.Single(result.Errors);
        Assert.Equal(share, error.Path);
        var shareNode = result.Root.Children.Single();
        Assert.True(shareNode.Flags.HasFlag(NodeFlags.ReadError));
        Assert.Equal(20, shareNode.Size); // the entry read before the failure is kept
    }

    [Fact]
    public async Task AccessDenied_IsNotRetried()
    {
        var secret = Path.Combine(_root, "secret");
        var lister = new FakeLister()
            .Add(_root, FakeLister.Dir("secret"))
            .FailListing(secret, new UnauthorizedAccessException("denied"), times: 100);

        var result = await new DiskScanner(lister).ScanAsync(_root, Fast);

        Assert.Equal(1, lister.CallsPerPath[secret]);
        Assert.Equal(0, result.Retries);
        Assert.Single(result.Errors);
        Assert.True(result.Root.Children.Single().Flags.HasFlag(NodeFlags.AccessDenied));
    }

    [Fact]
    public async Task RetriesCanBeSwitchedOff()
    {
        var lister = new FakeLister()
            .Add(_root, FakeLister.File("a.bin", 1))
            .FailListing(_root, NetworkDropped, times: 100);

        var result = await new DiskScanner(lister).ScanAsync(_root, new ScanOptions { RetryAttempts = 0 });

        Assert.Equal(1, lister.CallsPerPath[_root]);
        Assert.Single(result.Errors);
    }

    [Theory]
    [InlineData(0x80070040, true)]  // network name deleted
    [InlineData(0x80070035, true)]  // network path not found
    [InlineData(0x80070079, true)]  // semaphore timeout
    [InlineData(0x800704CF, true)]  // network unreachable (1231)
    [InlineData(0x80070005, false)] // access denied
    [InlineData(0x80070003, false)] // path not found
    [InlineData(0x80131620, false)] // generic IOException
    public void IsTransient_ClassifiesWin32ErrorsOfIOExceptions(uint hresult, bool expected)
    {
        Assert.Equal(expected, TransientErrors.IsTransient(new IOException("x", unchecked((int)hresult))));
    }

    [Fact]
    public void IsTransient_HandlesOtherExceptionTypes()
    {
        Assert.True(TransientErrors.IsTransient(new TimeoutException()));
        Assert.False(TransientErrors.IsTransient(new UnauthorizedAccessException()));
        Assert.False(TransientErrors.IsTransient(new InvalidOperationException()));
        Assert.True(TransientErrors.IsTransient(new DirectoryNotFoundException("x") { HResult = unchecked((int)0x80070035) }));
    }
}

public sealed class OwnerTests : IDisposable
{
    private readonly string _root = Path.TrimEndingDirectorySeparator(Directory.CreateTempSubdirectory("spaceman-test-").FullName);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private async Task<ScanResult> ScanSample(bool readOwners = true)
    {
        var sub = Path.Combine(_root, "sub");
        var lister = new FakeLister()
            .Add(
                _root,
                FakeLister.File("a1.bin", 100),
                FakeLister.File("a2.bin", 200),
                FakeLister.File("b1.bin", 400),
                FakeLister.File("unreadable.bin", 800),
                FakeLister.Dir("sub"))
            .Add(sub, FakeLister.File("b2.bin", 1600), FakeLister.File("a3.bin", 3200));

        return await new DiskScanner(lister, new FakeOwnerProvider())
            .ScanAsync(_root, new ScanOptions { ReadOwners = readOwners });
    }

    private static string OwnerName(ScanResult result, Node node) =>
        node.OwnerId < 0 ? "?" : result.Owners[node.OwnerId].Name;

    [Fact]
    public async Task Scan_AssignsOwnersToFilesAndResolvesTheirNames()
    {
        var result = await ScanSample();

        Assert.Equal(2, result.Owners.Count);
        Assert.Equal(new[] { @"DOM\alice", @"DOM\bob" }, result.Owners.Select(o => o.Name).OrderBy(n => n).ToArray());

        var files = Analyzer.Files(result.Root).ToDictionary(f => f.Name);
        Assert.Equal(@"DOM\alice", OwnerName(result, files["a1.bin"]));
        Assert.Equal(@"DOM\alice", OwnerName(result, files["a3.bin"]));
        Assert.Equal(@"DOM\bob", OwnerName(result, files["b1.bin"]));
        Assert.Equal(@"DOM\bob", OwnerName(result, files["b2.bin"]));
        Assert.Equal(-1, files["unreadable.bin"].OwnerId);
    }

    [Fact]
    public async Task Scan_WithoutOwnerOption_LeavesOwnersUnknown()
    {
        var result = await ScanSample(readOwners: false);

        Assert.Empty(result.Owners);
        Assert.All(Analyzer.Files(result.Root), f => Assert.Equal(-1, f.OwnerId));
    }

    [Fact]
    public async Task OwnerStats_SumsPerOwnerLargestFirstAndGroupsUnknown()
    {
        var result = await ScanSample();

        var stats = Analyzer.OwnerStats(result.Root, FileFilter.None);

        Assert.Equal(3, stats.Count);
        Assert.Equal(@"DOM\alice", result.Owners[stats[0].OwnerId].Name);
        Assert.Equal((3, 3500), (stats[0].Count, stats[0].Size));
        Assert.Equal(@"DOM\bob", result.Owners[stats[1].OwnerId].Name);
        Assert.Equal((2, 2000), (stats[1].Count, stats[1].Size));
        Assert.Equal(-1, stats[2].OwnerId);
        Assert.Equal((1, 800), (stats[2].Count, stats[2].Size));
    }

    [Fact]
    public async Task OwnerFilter_ListsOnlyFilesOfThatOwner()
    {
        var result = await ScanSample();
        var alice = result.Owners.ToList().FindIndex(o => o.Name == @"DOM\alice");

        var largest = Analyzer.LargestFiles(result.Root, new FileFilter { OwnerId = alice }, 10);
        var unknown = Analyzer.LargestFiles(result.Root, new FileFilter { OwnerId = -1 }, 10);

        Assert.Equal(new[] { "a3.bin", "a2.bin", "a1.bin" }, largest.Items.Select(n => n.Name).ToArray());
        Assert.Equal(new[] { "unreadable.bin" }, unknown.Items.Select(n => n.Name).ToArray());
    }

    [Fact]
    public async Task Store_RoundTripKeepsOwners()
    {
        var result = await ScanSample();
        var file = Path.Combine(_root, "scan.spaceman");

        ScanStore.Save(file, result);
        var loaded = ScanStore.Load(file);

        Assert.Equal(result.Owners, loaded.Owners);
        var before = Analyzer.Files(result.Root).OrderBy(f => f.Name).Select(f => (f.Name, f.OwnerId)).ToList();
        var after = Analyzer.Files(loaded.Root).OrderBy(f => f.Name).Select(f => (f.Name, f.OwnerId)).ToList();
        Assert.Equal(before, after);
    }

    [Fact]
    public void Store_CanStillLoadFilesWrittenByVersion1()
    {
        var file = Path.Combine(_root, "v1.spaceman");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString()))
        {
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
                CREATE TABLE errors (path TEXT NOT NULL, message TEXT NOT NULL);
                CREATE TABLE nodes (
                    id INTEGER PRIMARY KEY, parent_id INTEGER NULL, name TEXT NOT NULL, is_dir INTEGER NOT NULL,
                    size INTEGER NOT NULL, files INTEGER NOT NULL, dirs INTEGER NOT NULL, created INTEGER NOT NULL,
                    modified INTEGER NOT NULL, accessed INTEGER NOT NULL, attrs INTEGER NOT NULL, flags INTEGER NOT NULL);
                INSERT INTO meta VALUES ('version', '1'), ('source', 'old-root');
                INSERT INTO nodes VALUES (1, NULL, 'old-root', 1, 5, 1, 0, 0, 0, 0, 0, 0);
                INSERT INTO nodes VALUES (2, 1, 'f.bin', 0, 5, 1, 0, 0, 0, 0, 0, 0);
                """;
            cmd.ExecuteNonQuery();
        }

        var loaded = ScanStore.Load(file);

        Assert.Equal("old-root", loaded.Source);
        Assert.Empty(loaded.Owners);
        Assert.Equal(5, loaded.Root.Size);
        Assert.All(Analyzer.Files(loaded.Root), f => Assert.Equal(-1, f.OwnerId));
    }
}

public sealed class NetworkPathTests
{
    [Theory]
    [InlineData(@"\\server\share", true)]
    [InlineData(@"\\server", true)]
    [InlineData(@"\\server\share\folder\file.txt", true)]
    [InlineData("//server/share/x", true)]
    [InlineData(@"\\?\UNC\server\share", true)]
    [InlineData(@"\\?\C:\data", false)]
    [InlineData(@"C:\data", false)]
    [InlineData(@"Z:\", false)]
    [InlineData(@"\\", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsUnc_RecognizesUncPaths(string? path, bool expected)
    {
        Assert.Equal(expected, NetworkPaths.IsUnc(path));
    }

    [Theory]
    [InlineData(@"\\fs01\daten\a\b", "fs01", @"\\fs01\daten")]
    [InlineData(@"\\fs01\daten", "fs01", @"\\fs01\daten")]
    [InlineData(@"\\fs01\", "fs01", null)]
    [InlineData(@"\\?\UNC\fs01\daten\x", "fs01", @"\\fs01\daten")]
    [InlineData(@"C:\x", null, null)]
    public void ServerAndShareRoot_AreExtractedFromUncPaths(string path, string? server, string? shareRoot)
    {
        Assert.Equal(server, NetworkPaths.GetServer(path));
        Assert.Equal(shareRoot, NetworkPaths.GetShareRoot(path));
    }

    [Theory]
    [InlineData(@"\\fs01", true)]
    [InlineData(@"\\fs01\", true)]
    [InlineData(@"\\fs01\daten", false)]
    [InlineData(@"C:\x", false)]
    public void IsServerOnly_DetectsPathsWithoutShare(string path, bool expected)
    {
        Assert.Equal(expected, NetworkPaths.IsServerOnly(path));
    }

    [Fact]
    public void ScanOptionsForPath_UsesMoreParallelReadsForNetworkPaths()
    {
        Assert.Equal(ScanOptions.NetworkParallelism, ScanOptions.ForPath(@"\\server\share").MaxDegreeOfParallelism);
        Assert.Equal(ScanOptions.LocalParallelism, ScanOptions.ForPath(Path.GetTempPath()).MaxDegreeOfParallelism);
        Assert.True(ScanOptions.ForPath(Path.GetTempPath(), readOwners: true).ReadOwners);
    }
}

/// <summary>Tests that need real Windows services. They do nothing on other systems.</summary>
public sealed class WindowsIntegrationTests : IDisposable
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

    [Fact]
    public void WindowsOwnerProvider_ReadsAndResolvesTheOwnerOfAFile()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var file = Path.Combine(_dir, "owned.txt");
        File.WriteAllText(file, "x");
        var provider = new WindowsOwnerProvider();

        var sid = provider.GetOwnerSid(file, isDirectory: false);

        Assert.NotNull(sid);
        Assert.StartsWith("S-1-", sid);
        Assert.False(string.IsNullOrWhiteSpace(provider.ResolveName(sid!)));
        Assert.NotNull(provider.GetOwnerSid(_dir, isDirectory: true));
        Assert.Null(provider.GetOwnerSid(Path.Combine(_dir, "missing.txt"), isDirectory: false));
    }

    [Fact]
    public async Task Scan_WithOwnerOption_ReadsRealNtfsOwners()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllBytes(Path.Combine(_dir, "one.bin"), new byte[10]);
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllBytes(Path.Combine(_dir, "sub", "two.bin"), new byte[20]);

        var result = await new DiskScanner().ScanAsync(_dir, new ScanOptions { ReadOwners = true });

        Assert.NotEmpty(result.Owners);
        Assert.All(Analyzer.Files(result.Root), f => Assert.InRange(f.OwnerId, 0, result.Owners.Count - 1));
        Assert.All(result.Owners, o => Assert.False(string.IsNullOrWhiteSpace(o.Name)));
    }

    [Fact]
    public async Task Scan_FindsFilesBeyondTheClassicMaxPathLimit()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var deep = _dir;
        for (var i = 0; i < 12; i++)
        {
            deep = Path.Combine(deep, new string('d', 30) + i);
        }

        Directory.CreateDirectory(deep);
        File.WriteAllBytes(Path.Combine(deep, "deep.bin"), new byte[123]);
        Assert.True(deep.Length > 300);

        var result = await new DiskScanner().ScanAsync(_dir);

        Assert.Empty(result.Errors);
        Assert.Equal(123, result.Root.Size);
        Assert.Equal(1, result.Root.FileCount);
    }

    /// <summary>The CI workflow creates a local SMB share and passes its UNC path in SPACEMAN_TEST_UNC.</summary>
    private static string? UncTestPath => Environment.GetEnvironmentVariable("SPACEMAN_TEST_UNC");

    [Fact]
    public async Task Scan_WorksOverARealUncPath()
    {
        var unc = UncTestPath;
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(unc))
        {
            return;
        }

        Assert.True(NetworkPaths.IsUnc(unc));
        Assert.Equal(ScanOptions.NetworkParallelism, ScanOptions.ForPath(unc).MaxDegreeOfParallelism);

        var result = await new DiskScanner().ScanAsync(unc, ScanOptions.ForPath(unc, readOwners: true));

        Assert.Empty(result.Errors);
        Assert.Equal(50, result.Root.FileCount);
        Assert.Equal(50_000, result.Root.Size);
        Assert.NotEmpty(result.Owners);
    }

    [Fact]
    public void ShareEnumerator_ListsTheSharesOfAServer()
    {
        var unc = UncTestPath;
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(unc))
        {
            return;
        }

        var server = NetworkPaths.GetServer(unc)!;
        var shareName = NetworkPaths.GetShareRoot(unc)!.Split('\\').Last();

        var shares = ShareEnumerator.List(server);
        var withAdmin = ShareEnumerator.List(server, includeSpecial: true);

        Assert.Contains(shares, s => s.Name == shareName);
        Assert.DoesNotContain(shares, s => s.IsSpecial);
        Assert.True(withAdmin.Count >= shares.Count);
    }
}
