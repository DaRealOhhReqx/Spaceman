namespace Spaceman.Core.Model;

public static class TreeAggregator
{
    /// <summary>
    /// Computes folder totals (size, file and folder counts) bottom-up and sorts every folder's
    /// children by size, largest first. Iterative, so very deep trees cannot overflow the stack.
    /// </summary>
    public static void Aggregate(Node root)
    {
        // Pre-order: every node appears before its descendants.
        var order = new List<Node>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            order.Add(node);
            foreach (var child in node.Children)
            {
                stack.Push(child);
            }
        }

        // Reverse order: all descendants are finished before their parent is visited.
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var node = order[i];
            if (node.IsDirectory)
            {
                node.SortChildrenBySize();
            }

            var parent = node.Parent;
            if (parent is null)
            {
                continue;
            }

            parent.Size += node.Size;
            parent.FileCount += node.FileCount;
            if (node.IsDirectory)
            {
                parent.DirectoryCount += node.DirectoryCount + 1;
            }
        }
    }
}
