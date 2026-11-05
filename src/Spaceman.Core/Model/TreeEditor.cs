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
            }

            total += removed.Count;
        }

        return total;
    }
}
