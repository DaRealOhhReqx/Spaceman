using System.Collections.Concurrent;
using System.Diagnostics;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;

namespace Spaceman.Core.Duplicates;

public enum DuplicateStage
{
    /// <summary>Files are grouped by size (instant).</summary>
    Grouping,

    /// <summary>Start and end of files with equal size are compared.</summary>
    PartialHash,

    /// <summary>Whole files that still look identical are compared.</summary>
    FullHash,
}

public sealed record DuplicateProgress(DuplicateStage Stage, long Done, long Total, long BytesRead, string Current);

/// <summary>Files with identical content. Hard links to the same data count as one file.</summary>
/// <param name="Hash">Checksum of the whole content.</param>
/// <param name="Size">Size of each file in bytes.</param>
/// <param name="Files">Two or more files with this content, sorted by path.</param>
public sealed record DuplicateGroup(string Hash, long Size, IReadOnlyList<Node> Files)
{
    /// <summary>Space that would be freed by keeping only one copy.</summary>
    public long WastedBytes => Size * (Files.Count - 1);
}

public sealed class DuplicateResult
{
    /// <summary>Groups of identical files, those wasting the most space first.</summary>
    public required IReadOnlyList<DuplicateGroup> Groups { get; init; }

    /// <summary>Files that could not be read (locked, no permission, changed since the scan). They are not part of any group.</summary>
    public required IReadOnlyList<ScanError> Errors { get; init; }

    /// <summary>How many files were at least as large as the minimum size.</summary>
    public long FilesConsidered { get; init; }

    public long BytesRead { get; init; }

    public TimeSpan Duration { get; init; }

    /// <summary>True if the search was cancelled. The result is then empty, because incomplete groups would be misleading.</summary>
    public bool Cancelled { get; init; }

    public long WastedBytes => Groups.Sum(g => g.WastedBytes);
}

public sealed class DuplicateFinderOptions
{
    /// <summary>Smaller files are ignored. Empty files are always ignored.</summary>
    public long MinSize { get; init; } = 1L << 20;

    public HashKind Algorithm { get; init; } = HashKind.XxHash128;

    /// <summary>Files read in parallel. Reading whole files over a network is slow; fewer parallel reads are kinder to the server.</summary>
    public int MaxDegreeOfParallelism { get; init; } = Math.Clamp(Environment.ProcessorCount, 2, 8);

    /// <summary>Optional: remembers checksums of unchanged files between runs.</summary>
    public IHashCache? Cache { get; init; }

    /// <summary>Optional: detects hard links. Null = the platform default (NTFS file index on Windows).</summary>
    public IFileIdentityProvider? Identity { get; init; }
}

/// <summary>
/// Finds files with identical content in three steps, so most files are never read completely:
/// (1) same size, (2) same start and end, (3) same whole-file checksum.
/// </summary>
public static class DuplicateFinder
{
    private readonly record struct HashResult(string Hash, bool IsFull);

    private sealed class Run
    {
        public required DuplicateFinderOptions Options { get; init; }
        public required CancellationToken Token { get; init; }
        public long Done;
        public long Total;
        public long BytesRead;
        public volatile DuplicateStage Stage = DuplicateStage.Grouping;
        public string Current = string.Empty;
        public readonly ConcurrentQueue<ScanError> Errors = new();
        public readonly ConcurrentQueue<HashCacheEntry> NewEntries = new();

        public DuplicateProgress Snapshot() => new(
            Stage,
            Interlocked.Read(ref Done),
            Interlocked.Read(ref Total),
            Interlocked.Read(ref BytesRead),
            Current);
    }

    public static Task<DuplicateResult> FindAsync(
        IEnumerable<Node> files,
        DuplicateFinderOptions? options = null,
        IProgress<DuplicateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Find(files, options ?? new DuplicateFinderOptions(), progress, cancellationToken));
    }

    public static DuplicateResult Find(
        IEnumerable<Node> files,
        DuplicateFinderOptions options,
        IProgress<DuplicateProgress>? progress,
        CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var run = new Run { Options = options, Token = ct };
        using var timer = progress is null
            ? null
            : new Timer(_ => progress.Report(run.Snapshot()), null, 200, 200);

        var groups = new List<DuplicateGroup>();
        long considered = 0;
        var cancelled = false;

        try
        {
            // Step 1: only files that share their size with another file can be duplicates.
            run.Stage = DuplicateStage.Grouping;
            var minSize = Math.Max(1, options.MinSize);
            var bySize = new Dictionary<long, List<Node>>();
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                if (file.IsDirectory || file.Size < minSize || file.Flags.HasFlag(NodeFlags.CloudPlaceholder))
                {
                    continue;
                }

                considered++;
                if (!bySize.TryGetValue(file.Size, out var list))
                {
                    bySize[file.Size] = list = new List<Node>();
                }

                list.Add(file);
            }

            var candidates = bySize.Values.Where(l => l.Count >= 2).SelectMany(l => l).ToList();
            var parallel = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(1, options.MaxDegreeOfParallelism),
                CancellationToken = ct,
            };

            // Step 2: hash the start and end of each candidate (small files are hashed completely right away).
            run.Stage = DuplicateStage.PartialHash;
            Interlocked.Exchange(ref run.Total, candidates.Count);
            Interlocked.Exchange(ref run.Done, 0);
            var first = new ConcurrentDictionary<Node, HashResult>();
            Parallel.ForEach(candidates, parallel, node =>
            {
                if (HashOne(node, wantFull: false, run) is { } result)
                {
                    first[node] = result;
                }
            });
            StoreInCache(options.Cache, run);

            var sameStart = candidates
                .Where(first.ContainsKey)
                .GroupBy(n => (n.Size, first[n].Hash))
                .Where(g => g.Count() >= 2)
                .SelectMany(g => g)
                .ToList();

            // Step 3: read the remaining files completely.
            var needFull = sameStart.Where(n => !first[n].IsFull).ToList();
            run.Stage = DuplicateStage.FullHash;
            Interlocked.Exchange(ref run.Total, needFull.Count);
            Interlocked.Exchange(ref run.Done, 0);
            var second = new ConcurrentDictionary<Node, string>();
            Parallel.ForEach(needFull, parallel, node =>
            {
                if (HashOne(node, wantFull: true, run) is { } result)
                {
                    second[node] = result.Hash;
                }
            });
            StoreInCache(options.Cache, run);

            string FullHashOf(Node node) => first[node].IsFull ? first[node].Hash : second[node];

            var identical = sameStart
                .Where(n => first[n].IsFull || second.ContainsKey(n))
                .GroupBy(n => (Size: n.Size, Hash: FullHashOf(n)))
                .Where(g => g.Count() >= 2);

            var identity = options.Identity ?? CreateDefaultIdentityProvider();
            foreach (var group in identical)
            {
                ct.ThrowIfCancellationRequested();
                var ordered = group.OrderBy(n => n.FullPath, StringComparer.OrdinalIgnoreCase).ToList();
                var distinct = RemoveHardLinks(ordered, identity);
                if (distinct.Count >= 2)
                {
                    groups.Add(new DuplicateGroup(group.Key.Hash, group.Key.Size, distinct));
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException || (ex is AggregateException && ct.IsCancellationRequested))
        {
            cancelled = true;
            groups.Clear();
        }

        groups.Sort((a, b) =>
        {
            var byWaste = b.WastedBytes.CompareTo(a.WastedBytes);
            return byWaste != 0
                ? byWaste
                : string.Compare(a.Files[0].FullPath, b.Files[0].FullPath, StringComparison.OrdinalIgnoreCase);
        });

        timer?.Dispose();
        progress?.Report(run.Snapshot());
        stopwatch.Stop();

        return new DuplicateResult
        {
            Groups = groups,
            Errors = run.Errors.ToArray(),
            FilesConsidered = considered,
            BytesRead = Interlocked.Read(ref run.BytesRead),
            Duration = stopwatch.Elapsed,
            Cancelled = cancelled,
        };
    }

    private static HashResult? HashOne(Node node, bool wantFull, Run run)
    {
        var path = node.FullPath;
        run.Current = path;
        var algorithm = run.Options.Algorithm;
        var algorithmName = algorithm.ToString();
        var cache = run.Options.Cache;

        // Files up to twice the quick-check size are hashed completely in the first pass; they need no second pass.
        var isFull = wantFull || node.Size <= 2L * FileHasher.PartialBytes;
        var kind = isFull ? "full" : "partial";

        try
        {
            if (cache is not null && cache.TryGet(path, node.Size, node.Modified.Ticks, algorithmName, kind, out var cached))
            {
                return new HashResult(cached, isFull);
            }

            using var handle = File.OpenHandle(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.SequentialScan);
            if (RandomAccess.GetLength(handle) != node.Size)
            {
                throw new IOException("The file changed since the scan.");
            }

            void CountBytes(long count) => Interlocked.Add(ref run.BytesRead, count);
            var hash = isFull
                ? FileHasher.Full(handle, node.Size, algorithm, run.Token, CountBytes)
                : FileHasher.Partial(handle, node.Size, algorithm, CountBytes);

            run.NewEntries.Enqueue(new HashCacheEntry(path, node.Size, node.Modified.Ticks, algorithmName, kind, hash));
            return new HashResult(hash, isFull);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException or System.Security.SecurityException)
        {
            // One unreadable file (odd name, no access, gone) is reported and skipped; the search goes on.
            run.Errors.Enqueue(new ScanError(path, ex.Message));
            return null;
        }
        finally
        {
            Interlocked.Increment(ref run.Done);
        }
    }

    private static void StoreInCache(IHashCache? cache, Run run)
    {
        if (cache is null)
        {
            return;
        }

        var batch = new List<HashCacheEntry>();
        while (run.NewEntries.TryDequeue(out var entry))
        {
            batch.Add(entry);
        }

        if (batch.Count == 0)
        {
            return;
        }

        try
        {
            cache.Store(batch);
        }
        catch (Exception)
        {
            // The cache only saves time; a failing cache must not fail the search.
        }
    }

    /// <summary>Hard links point to the same data: deleting one frees no space, so only one of them counts.</summary>
    private static List<Node> RemoveHardLinks(List<Node> files, IFileIdentityProvider? identity)
    {
        if (identity is null)
        {
            return files;
        }

        var seen = new HashSet<FileIdentity>();
        var unique = new List<Node>(files.Count);
        foreach (var file in files)
        {
            var id = identity.Get(file.FullPath);
            if (id is null || seen.Add(id.Value))
            {
                unique.Add(file);
            }
        }

        return unique;
    }

    private static IFileIdentityProvider? CreateDefaultIdentityProvider()
    {
        return OperatingSystem.IsWindows() ? new WindowsFileIdentityProvider() : null;
    }
}
