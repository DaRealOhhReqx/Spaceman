using Spaceman.Core.Model;
using Spaceman.Core.Util;

namespace Spaceman.Core.Analysis;

/// <summary>Which timestamp is used to decide how old a file is.</summary>
public enum AgeBasis
{
    Modified,
    Created,
    Accessed,
}

public enum AgeBucket
{
    Under1Month,
    Under6Months,
    Under1Year,
    Years1To3,
    Over3Years,
    Unknown,
}

/// <summary>Limits which files are considered by an analysis. All set conditions must match.</summary>
public sealed class FileFilter
{
    public static FileFilter None { get; } = new();

    /// <summary>Minimum size in bytes.</summary>
    public long MinSize { get; init; }

    /// <summary>Only files of this category; null = all.</summary>
    public FileCategory? Category { get; init; }

    /// <summary>Only files of this owner (index into the scan's owner list, -1 = unknown owner); null = all.</summary>
    public int? OwnerId { get; init; }

    /// <summary>Case-insensitive text that must appear in the file name or full path.</summary>
    public string? Text { get; init; }

    /// <summary>
    /// The filter as a function for one pass over a tree. With a search text it remembers whether the current
    /// folder's path contains the text, so the full path is built once per folder instead of once per file.
    /// Not thread-safe: create one per pass.
    /// </summary>
    public Func<Node, bool> CreateMatcher()
    {
        if (string.IsNullOrEmpty(Text))
        {
            return Matches;
        }

        var text = Text;
        var spansFolders = text.IndexOfAny(new[] { '\\', '/' }) >= 0;
        Node? lastFolder = null;
        var folderMatches = false;
        return file =>
        {
            if (!MatchesExceptText(file))
            {
                return false;
            }

            if (file.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // full path = folder path + separator + name: without a separator in it, the text either lies
            // in the name (checked) or in the folder path.
            if (spansFolders || file.Parent is not { } folder)
            {
                return file.FullPath.Contains(text, StringComparison.OrdinalIgnoreCase);
            }

            if (!ReferenceEquals(folder, lastFolder))
            {
                lastFolder = folder;
                folderMatches = folder.FullPath.Contains(text, StringComparison.OrdinalIgnoreCase);
            }

            return folderMatches;
        };
    }

    public bool Matches(Node file)
    {
        if (!MatchesExceptText(file))
        {
            return false;
        }

        return string.IsNullOrEmpty(Text)
               || file.Name.Contains(Text, StringComparison.OrdinalIgnoreCase)
               || file.FullPath.Contains(Text, StringComparison.OrdinalIgnoreCase);
    }

    private bool MatchesExceptText(Node file)
    {
        if (file.Size < MinSize)
        {
            return false;
        }

        if (Category is { } category && FileCategories.Of(file.Extension) != category)
        {
            return false;
        }

        return OwnerId is not { } owner || file.OwnerId == owner;
    }
}

/// <param name="Items">The best matches, already sorted.</param>
/// <param name="TotalCount">How many files matched in total (not only the shown ones).</param>
/// <param name="TotalSize">Total size in bytes of all matches.</param>
public sealed record FileListResult(IReadOnlyList<Node> Items, long TotalCount, long TotalSize);

public sealed record TypeStat(string Extension, FileCategory Category, long Count, long Size);

public sealed record AgeStat(AgeBucket Bucket, long Count, long Size);

/// <param name="OwnerId">Index into the scan's owner list, or -1 for files whose owner is unknown.</param>
public sealed record OwnerStat(int OwnerId, long Count, long Size);

/// <summary>Evaluations over a scanned tree. Pure functions, independent of the UI.</summary>
public static class Analyzer
{
    /// <summary>Timestamps before this are treated as "unknown" (e.g. 1601 from Windows, 1970 zero timestamps).</summary>
    private static readonly DateTime EarliestPlausibleDate = new(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>All files below <paramref name="scope"/> (or the scope itself if it is a file).</summary>
    public static IEnumerable<Node> Files(Node scope)
    {
        if (!scope.IsDirectory)
        {
            yield return scope;
            yield break;
        }

        var stack = new Stack<Node>();
        stack.Push(scope);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var child in dir.Children)
            {
                if (child.IsDirectory)
                {
                    stack.Push(child);
                }
                else
                {
                    yield return child;
                }
            }
        }
    }

    public static DateTime DateOf(Node node, AgeBasis basis) => basis switch
    {
        AgeBasis.Created => node.Created,
        AgeBasis.Accessed => node.Accessed,
        _ => node.Modified,
    };

    public static bool IsUnknownDate(DateTime date) => date < EarliestPlausibleDate;

    public static AgeBucket BucketOf(DateTime date, DateTime nowUtc)
    {
        if (IsUnknownDate(date))
        {
            return AgeBucket.Unknown;
        }

        if (date >= nowUtc.AddMonths(-1))
        {
            return AgeBucket.Under1Month; // also covers dates in the future
        }

        if (date >= nowUtc.AddMonths(-6))
        {
            return AgeBucket.Under6Months;
        }

        if (date >= nowUtc.AddYears(-1))
        {
            return AgeBucket.Under1Year;
        }

        return date >= nowUtc.AddYears(-3) ? AgeBucket.Years1To3 : AgeBucket.Over3Years;
    }

    /// <summary>The <paramref name="limit"/> largest matching files, largest first.</summary>
    public static FileListResult LargestFiles(Node scope, FileFilter filter, int limit)
    {
        return TopN(Files(scope).Where(filter.CreateMatcher()), limit, n => n.Size);
    }

    /// <summary>
    /// Files whose date (see <paramref name="basis"/>) is before <paramref name="olderThanUtc"/>.
    /// Files without a plausible date are not listed. Sorted by size, or oldest first if <paramref name="oldestFirst"/>.
    /// </summary>
    public static FileListResult OldFiles(
        Node scope, FileFilter filter, AgeBasis basis, DateTime olderThanUtc, int limit, bool oldestFirst = false)
    {
        var matches = filter.CreateMatcher();
        var candidates = Files(scope).Where(f =>
        {
            var date = DateOf(f, basis);
            return !IsUnknownDate(date) && date < olderThanUtc && matches(f);
        });

        // Larger key = better. Oldest first means a smaller date wins.
        Func<Node, long> key = oldestFirst ? n => -DateOf(n, basis).Ticks : n => n.Size;
        return TopN(candidates, limit, key);
    }

    /// <summary>Count and size per file extension, largest first.</summary>
    public static IReadOnlyList<TypeStat> FileTypes(Node scope, FileFilter filter)
    {
        var map = new Dictionary<string, (long Count, long Size)>(StringComparer.Ordinal);
        var matches = filter.CreateMatcher();
        foreach (var file in Files(scope))
        {
            if (!matches(file))
            {
                continue;
            }

            var ext = file.Extension;
            map.TryGetValue(ext, out var entry);
            map[ext] = (entry.Count + 1, entry.Size + file.Size);
        }

        return map
            .Select(kv => new TypeStat(kv.Key, FileCategories.Of(kv.Key), kv.Value.Count, kv.Value.Size))
            .OrderByDescending(t => t.Size)
            .ThenBy(t => t.Extension, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Count and size of files per owner, largest first. Files without a known owner are grouped under -1.</summary>
    public static IReadOnlyList<OwnerStat> OwnerStats(Node scope, FileFilter filter)
    {
        var map = new Dictionary<int, (long Count, long Size)>();
        var matches = filter.CreateMatcher();
        foreach (var file in Files(scope))
        {
            if (!matches(file))
            {
                continue;
            }

            var id = file.OwnerId < 0 ? -1 : file.OwnerId;
            map.TryGetValue(id, out var entry);
            map[id] = (entry.Count + 1, entry.Size + file.Size);
        }

        return map
            .Select(kv => new OwnerStat(kv.Key, kv.Value.Count, kv.Value.Size))
            .OrderByDescending(o => o.Size)
            .ThenBy(o => o.OwnerId)
            .ToList();
    }

    /// <summary>Count and size per age class. Always returns all classes, in order from newest to oldest.</summary>
    public static IReadOnlyList<AgeStat> AgeDistribution(Node scope, FileFilter filter, AgeBasis basis, DateTime nowUtc)
    {
        var buckets = Enum.GetValues<AgeBucket>();
        var counts = new long[buckets.Length];
        var sizes = new long[buckets.Length];
        var matches = filter.CreateMatcher();
        foreach (var file in Files(scope))
        {
            if (!matches(file))
            {
                continue;
            }

            var index = (int)BucketOf(DateOf(file, basis), nowUtc);
            counts[index]++;
            sizes[index] += file.Size;
        }

        return buckets.Select(b => new AgeStat(b, counts[(int)b], sizes[(int)b])).ToList();
    }

    /// <summary>Keeps only the best <paramref name="limit"/> items (by <paramref name="key"/>, larger = better) using a small heap.</summary>
    private static FileListResult TopN(IEnumerable<Node> source, int limit, Func<Node, long> key)
    {
        limit = Math.Max(0, limit);
        var heap = new PriorityQueue<Node, long>(); // smallest key on top = first to be dropped
        long totalCount = 0;
        long totalSize = 0;

        foreach (var node in source)
        {
            totalCount++;
            totalSize += node.Size;
            if (limit == 0)
            {
                continue;
            }

            if (heap.Count < limit)
            {
                heap.Enqueue(node, key(node));
            }
            else if (heap.TryPeek(out _, out var worst) && key(node) > worst)
            {
                heap.DequeueEnqueue(node, key(node));
            }
        }

        var items = new List<Node>(heap.Count);
        while (heap.Count > 0)
        {
            items.Add(heap.Dequeue());
        }

        items.Sort((a, b) =>
        {
            var byKey = key(b).CompareTo(key(a));
            return byKey != 0 ? byKey : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });
        return new FileListResult(items, totalCount, totalSize);
    }
}
