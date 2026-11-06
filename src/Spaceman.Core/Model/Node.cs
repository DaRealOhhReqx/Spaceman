namespace Spaceman.Core.Model;

[Flags]
public enum NodeFlags
{
    None = 0,

    /// <summary>Symlink / junction. Not followed, so its content is not counted.</summary>
    ReparsePoint = 1,

    /// <summary>The folder could not be read (access denied). Its size is incomplete.</summary>
    AccessDenied = 2,

    /// <summary>Cloud placeholder (e.g. OneDrive, not downloaded). Counted as 0 bytes on disk.</summary>
    CloudPlaceholder = 4,

    /// <summary>The folder could not be read completely (I/O error, path too long, ...).</summary>
    ReadError = 8,
}

/// <summary>
/// A file or folder in the scanned tree. For folders, <see cref="Size"/>, <see cref="FileCount"/>
/// and <see cref="DirectoryCount"/> are totals over the whole subtree (set by <see cref="TreeAggregator"/>).
/// </summary>
public sealed class Node
{
    private static readonly IReadOnlyList<Node> NoChildren = Array.Empty<Node>();
    private List<Node>? _children;

    public Node(string name, bool isDirectory, Node? parent)
    {
        Name = name;
        IsDirectory = isDirectory;
        Parent = parent;
        if (!isDirectory)
        {
            FileCount = 1;
        }
    }

    public string Name { get; }
    public bool IsDirectory { get; }
    public Node? Parent { get; }

    /// <summary>Bytes (files: own size, folders: total of subtree).</summary>
    public long Size { get; set; }

    /// <summary>Number of files in the subtree (files: 1).</summary>
    public long FileCount { get; set; }

    /// <summary>Number of folders in the subtree, not counting the folder itself.</summary>
    public long DirectoryCount { get; set; }

    public DateTime Created { get; set; }
    public DateTime Modified { get; set; }
    public DateTime Accessed { get; set; }
    public FileAttributes Attributes { get; set; }
    public NodeFlags Flags { get; set; }

    /// <summary>Index into <c>ScanResult.Owners</c>, or -1 if the owner is unknown or was not read.</summary>
    public int OwnerId { get; set; } = -1;

    public IReadOnlyList<Node> Children => _children ?? NoChildren;

    public string Extension => IsDirectory ? string.Empty : Path.GetExtension(Name).ToLowerInvariant();

    public string FullPath
    {
        get
        {
            if (Parent is null)
            {
                return Name;
            }

            // Built without recursion: very deep folder trees must not overflow the stack.
            var names = new List<string>();
            var node = this;
            while (node.Parent is not null)
            {
                names.Add(node.Name);
                node = node.Parent;
            }

            var builder = new System.Text.StringBuilder(node.Name, node.Name.Length + names.Sum(n => n.Length + 1));
            for (var i = names.Count - 1; i >= 0; i--)
            {
                var last = builder.Length > 0 ? builder[^1] : '\0';
                if (last != '\\' && last != '/')
                {
                    builder.Append(Path.DirectorySeparatorChar);
                }

                builder.Append(names[i]);
            }

            return builder.ToString();
        }
    }

    public void AddChild(Node child) => (_children ??= new List<Node>()).Add(child);

    public void SortChildrenBySize() => _children?.Sort(CompareBySizeDescending);

    /// <summary>Removes the given nodes from this folder's children and returns those that were actually removed.</summary>
    public IReadOnlyList<Node> RemoveChildren(HashSet<Node> toRemove)
    {
        if (_children is null)
        {
            return Array.Empty<Node>();
        }

        var removed = _children.Where(toRemove.Contains).ToList();
        if (removed.Count > 0)
        {
            _children.RemoveAll(toRemove.Contains);
        }

        return removed;
    }

    public static int CompareBySizeDescending(Node a, Node b)
    {
        var bySize = b.Size.CompareTo(a.Size);
        return bySize != 0 ? bySize : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() => Name;
}
