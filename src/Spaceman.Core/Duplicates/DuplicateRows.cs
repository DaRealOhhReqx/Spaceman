using Spaceman.Core.Model;

namespace Spaceman.Core.Duplicates;

/// <summary>What would happen to a file of a duplicate group.</summary>
public enum DuplicateRowAction
{
    /// <summary>This copy stays.</summary>
    Keep,

    /// <summary>This copy is planned for deletion.</summary>
    Delete,

    /// <summary>This copy stays because it lies in a protected folder.</summary>
    Protected,

    /// <summary>The group is left untouched (see <see cref="DuplicateRowInfo.Reason"/>).</summary>
    Skipped,
}

/// <param name="GroupNumber">1-based number of the group, in the order of the groups.</param>
/// <param name="Reason">Why the group is skipped; null for all other actions.</param>
public sealed record DuplicateRowInfo(int GroupNumber, Node Node, DuplicateRowAction Action, SkipReason? Reason);

public static class DuplicateRows
{
    /// <summary>
    /// Lists every file of every group together with what the plan does with it:
    /// per group first the copy that stays, then protected copies, then the copies to delete.
    /// </summary>
    public static IReadOnlyList<DuplicateRowInfo> Build(IReadOnlyList<DuplicateGroup> groups, CleanupPlan plan)
    {
        var actionByGroup = new Dictionary<DuplicateGroup, CleanupAction>(ReferenceEqualityComparer.Instance);
        foreach (var action in plan.Actions)
        {
            actionByGroup[action.Group] = action;
        }

        var reasonByGroup = new Dictionary<DuplicateGroup, SkipReason>(ReferenceEqualityComparer.Instance);
        foreach (var skipped in plan.Skipped)
        {
            reasonByGroup[skipped.Group] = skipped.Reason;
        }

        var rows = new List<DuplicateRowInfo>();
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var number = i + 1;
            if (actionByGroup.TryGetValue(group, out var action))
            {
                rows.Add(new DuplicateRowInfo(number, action.Keep, DuplicateRowAction.Keep, null));
                rows.AddRange(action.Untouched.Select(n => new DuplicateRowInfo(number, n, DuplicateRowAction.Protected, null)));
                rows.AddRange(action.Delete.Select(n => new DuplicateRowInfo(number, n, DuplicateRowAction.Delete, null)));
            }
            else
            {
                SkipReason? reason = reasonByGroup.TryGetValue(group, out var found) ? found : null;
                rows.AddRange(group.Files.Select(n => new DuplicateRowInfo(number, n, DuplicateRowAction.Skipped, reason)));
            }
        }

        return rows;
    }
}
