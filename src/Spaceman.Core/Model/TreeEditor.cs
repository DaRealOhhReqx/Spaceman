namespace Spaceman.Core.Model;

/// <summary>Changes the scanned tree after files were deleted, so sizes stay correct without a new scan.</summary>
public static class TreeEditor
{
    /// <summary>
    /// Removes files from the tree and subtracts their size and count from every parent folder.
    /// Folders themselves are kept, even if they become empty. Returns the number of files removed.
    /// </summary>
    public static int RemoveFiles(IEnumerable<Node> files)
    {
        var total = 0;
        var shrunk = new HashSet<Node>();
        foreach (var byParent in files.Where(f => !f.IsDirectory && f.Parent is not null).GroupBy(f => f.Parent!))
        {
            var removed = byParent.Key.RemoveChildren(byParent.ToHashSet());
            if (removed.Count == 0)
            {
                continue;
            }

            var size = removed.Sum(f => f.Size);
            for (var folder = byParent.Key; folder is not null; folder = folder.Parent)
            {
                folder.Size -= size;
                folder.FileCount -= removed.Count;
                shrunk.Add(folder);
            }

            total += removed.Count;
        }

        // Folders that got smaller may now belong further down: keep every list sorted by size, largest first,
        // like after a scan (the folder tree and the treemap show children in this order).
        foreach (var parent in shrunk.Select(f => f.Parent).OfType<Node>().Distinct())
        {
            parent.SortChildrenBySize();
        }

        return total;
    }
}
