using Spaceman.Core.Analysis;
using Spaceman.Core.Model;

namespace Spaceman.Core.Duplicates;

/// <summary>Which copy of a group of identical files stays. All other (unprotected) copies are planned for deletion.</summary>
public enum KeepRule
{
    /// <summary>The copy with the oldest modification date stays.</summary>
    Oldest,

    /// <summary>The copy with the newest modification date stays.</summary>
    Newest,

    /// <summary>The copy with the shortest path stays.</summary>
    ShortestPath,

    /// <summary>A copy inside <see cref="CleanupOptions.PreferredFolder"/> stays. Groups without such a copy are left untouched.</summary>
    PreferredFolder,
}

public enum SkipReason
{
    /// <summary>Every copy lies in a protected folder or is a system file.</summary>
    AllCopiesProtected,

    /// <summary>The rule is "preferred folder", but no copy lies in that folder.</summary>
    NoCopyInPreferredFolder,
}

public sealed class CleanupOptions
{
    public KeepRule Rule { get; init; } = KeepRule.Oldest;

    /// <summary>Used by <see cref="KeepRule.PreferredFolder"/>.</summary>
    public string? PreferredFolder { get; init; }

    /// <summary>Files in these folders are never deleted (and are preferred as the copy to keep).</summary>
    public IReadOnlyList<string> ProtectedFolders { get; init; } = ProtectedPaths.Default();
}

/// <param name="Keep">The copy that stays.</param>
/// <param name="Delete">The copies to delete. Never empty, never contains <paramref name="Keep"/>.</param>
/// <param name="Untouched">Further copies that stay because they are protected.</param>
public sealed record CleanupAction(
    DuplicateGroup Group,
    Node Keep,
    IReadOnlyList<Node> Delete,
    IReadOnlyList<Node> Untouched);

public sealed record SkippedGroup(DuplicateGroup Group, SkipReason Reason);

public sealed class CleanupPlan
{
    public CleanupPlan(IReadOnlyList<CleanupAction> actions, IReadOnlyList<SkippedGroup> skipped)
    {
        Actions = actions;
        Skipped = skipped;
    }

    public IReadOnlyList<CleanupAction> Actions { get; }

    public IReadOnlyList<SkippedGroup> Skipped { get; }

    public int FilesToDelete => Actions.Sum(a => a.Delete.Count);

    public long BytesToFree => Actions.Sum(a => a.Group.Size * a.Delete.Count);
}

/// <summary>Folders and files that must never be deleted automatically.</summary>
public static class ProtectedPaths
{
    /// <summary>Windows, System32, Program Files (both) and ProgramData. Empty on systems that have none of these.</summary>
    public static IReadOnlyList<string> Default()
    {
        var folders = new List<string>();

        void Add(Environment.SpecialFolder folder)
        {
            var path = Environment.GetFolderPath(folder);
            if (!string.IsNullOrWhiteSpace(path))
            {
                folders.Add(path);
            }
        }

        Add(Environment.SpecialFolder.Windows);
        Add(Environment.SpecialFolder.System);
        Add(Environment.SpecialFolder.ProgramFiles);
        Add(Environment.SpecialFolder.ProgramFilesX86);
        Add(Environment.SpecialFolder.CommonApplicationData);
        return folders.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>True if <paramref name="path"/> is the folder itself or lies below it (compared without regard to case).</summary>
    public static bool IsUnder(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        // Both kinds of slashes are handled by hand, so the result does not depend on the operating system.
        // A drive root such as "C:\" becomes "C:", which works because the next character must be a slash.
        var root = folder.Trim().TrimEnd('\\', '/');
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return path.Length == root.Length || path[root.Length] == '\\' || path[root.Length] == '/';
    }

    public static bool IsProtected(string path, FileAttributes attributes, IEnumerable<string> protectedFolders)
    {
        if ((attributes & FileAttributes.System) != 0)
        {
            return true;
        }

        if (path.Contains(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\System Volume Information\", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return protectedFolders.Any(folder => IsUnder(path, folder));
    }
}

/// <summary>Decides, without touching any file, which copies of each duplicate group would be deleted (the "preview").</summary>
public static class CleanupPlanner
{
    private sealed class Candidate
    {
        public required Node Node { get; init; }
        public required string Path { get; init; }
        public bool Protected { get; init; }
    }

    public static CleanupPlan Plan(IEnumerable<DuplicateGroup> groups, CleanupOptions options)
    {
        var actions = new List<CleanupAction>();
        var skipped = new List<SkippedGroup>();
        var preferred = string.IsNullOrWhiteSpace(options.PreferredFolder) ? null : options.PreferredFolder.Trim();

        foreach (var group in groups)
        {
            if (group.Files.Count < 2)
            {
                continue;
            }

            var all = group.Files
                .Select(file =>
                {
                    var path = file.FullPath;
                    return new Candidate
                    {
                        Node = file,
                        Path = path,
                        Protected = ProtectedPaths.IsProtected(path, file.Attributes, options.ProtectedFolders),
                    };
                })
                .ToList();

            var unprotected = all.Where(c => !c.Protected).ToList();
            var protectedCopies = all.Where(c => c.Protected).ToList();
            if (unprotected.Count == 0)
            {
                skipped.Add(new SkippedGroup(group, SkipReason.AllCopiesProtected));
                continue;
            }

            Candidate keeper;
            if (options.Rule == KeepRule.PreferredFolder)
            {
                var inPreferred = preferred is null
                    ? new List<Candidate>()
                    : all.Where(c => ProtectedPaths.IsUnder(c.Path, preferred)).ToList();
                if (inPreferred.Count == 0)
                {
                    skipped.Add(new SkippedGroup(group, SkipReason.NoCopyInPreferredFolder));
                    continue;
                }

                var pool = inPreferred.Any(c => c.Protected) ? inPreferred.Where(c => c.Protected).ToList() : inPreferred;
                keeper = Pick(pool, KeepRule.Oldest);
            }
            else
            {
                // A protected copy cannot be deleted anyway, so it is the one that stays.
                var pool = protectedCopies.Count > 0 ? protectedCopies : all;
                keeper = Pick(pool, options.Rule);
            }

            var delete = unprotected.Where(c => !ReferenceEquals(c, keeper)).Select(c => c.Node).ToList();
            if (delete.Count == 0)
            {
                continue;
            }

            var untouched = protectedCopies.Where(c => !ReferenceEquals(c, keeper)).Select(c => c.Node).ToList();
            actions.Add(new CleanupAction(group, keeper.Node, delete, untouched));
        }

        return new CleanupPlan(actions, skipped);
    }

    private static Candidate Pick(List<Candidate> pool, KeepRule rule)
    {
        // Files without a plausible date are never preferred by a date rule.
        static long OldestKey(Candidate c) =>
            Analyzer.IsUnknownDate(c.Node.Modified) ? long.MaxValue : c.Node.Modified.Ticks;

        static long NewestKey(Candidate c) =>
            Analyzer.IsUnknownDate(c.Node.Modified) ? long.MinValue : c.Node.Modified.Ticks;

        IOrderedEnumerable<Candidate> ordered = rule switch
        {
            KeepRule.Newest => pool.OrderByDescending(NewestKey).ThenBy(c => c.Path.Length),
            KeepRule.ShortestPath => pool.OrderBy(c => c.Path.Length).ThenBy(OldestKey),
            _ => pool.OrderBy(OldestKey).ThenBy(c => c.Path.Length),
        };

        return ordered.ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase).First();
    }
}
