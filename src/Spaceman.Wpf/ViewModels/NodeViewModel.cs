using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Spaceman.Core.Model;
using Spaceman.Core.Util;
using Spaceman.Wpf.Localization;

namespace Spaceman.Wpf.ViewModels;

/// <summary>A row of the folder tree. Children are created lazily when a folder is expanded.</summary>
public sealed class NodeViewModel : ViewModelBase, INodeItem
{
    /// <summary>Folders with more children show only the largest ones plus a "… N more" row.</summary>
    private const int MaxChildren = 3000;

    private readonly Action<Node>? _onSelected;
    private readonly string? _label;
    private bool _isExpanded;
    private bool _isSelected;
    private bool _loaded;

    public NodeViewModel(Node node, long parentSize, bool isRoot, Action<Node> onSelected)
    {
        Node = node;
        _onSelected = onSelected;
        Percent = isRoot ? 100 : parentSize > 0 ? 100.0 * node.Size / parentSize : 0;
        if (node.IsDirectory && node.Children.Count > 0)
        {
            // Placeholder so the expander arrow is shown; replaced on first expand.
            Children = new ObservableCollection<NodeViewModel> { new("…") };
        }
    }

    private NodeViewModel(string label)
    {
        _label = label;
    }

    /// <summary>Context menu command: shows the item in Windows Explorer. Parameter: an <see cref="INodeItem"/> (tree row or list row).</summary>
    public static ICommand OpenInExplorerCommand { get; } = new RelayCommand(parameter =>
    {
        if (NodeActions.NodeFrom(parameter) is not { } node)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{node.FullPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SpaceMessageBox.Show(ex.Message, "Spaceman", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    });

    /// <summary>Context menu command: copies the full path to the clipboard. Parameter: an <see cref="INodeItem"/> (tree row or list row).</summary>
    public static ICommand CopyPathCommand { get; } = new RelayCommand(parameter =>
    {
        if (NodeActions.NodeFrom(parameter) is not { } node)
        {
            return;
        }

        try
        {
            Clipboard.SetText(node.FullPath);
        }
        catch (Exception ex)
        {
            // The clipboard can be locked by another process.
            SpaceMessageBox.Show(ex.Message, "Spaceman", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    });

    /// <summary>Context menu command: moves the selected files to the recycle bin (after a confirmation).</summary>
    public static ICommand DeleteToRecycleCommand { get; } = new RelayCommand(
        parameter => NodeActions.RequestDelete(NodeActions.FilesFrom(parameter), recycle: true),
        parameter => NodeActions.CanDelete(parameter));

    /// <summary>Context menu command: deletes the selected files for good (after a confirmation).</summary>
    public static ICommand DeletePermanentlyCommand { get; } = new RelayCommand(
        parameter => NodeActions.RequestDelete(NodeActions.FilesFrom(parameter), recycle: false),
        parameter => NodeActions.CanDelete(parameter));

    public Node? Node { get; }

    public ObservableCollection<NodeViewModel>? Children { get; private set; }

    public double Percent { get; }

    public string Name => _label ?? Node!.Name;

    public string Icon => Node is null ? string.Empty : Node.IsDirectory ? "📁" : "📄";

    public string SizeText => Node is null ? string.Empty : SizeFormatter.Format(Node.Size, Loc.Instance.Culture);

    public string PercentText => Node is null ? string.Empty : Percent.ToString("0.0", Loc.Instance.Culture) + " %";

    public string ToolTipText
    {
        get
        {
            if (Node is null)
            {
                return string.Empty;
            }

            var c = Loc.Instance.Culture;
            var lines = new List<string>
            {
                Node.FullPath,
                $"{Loc.T("Size")}: {SizeFormatter.Format(Node.Size, c)} ({Node.Size.ToString("N0", c)} B)",
            };
            if (Node.IsDirectory)
            {
                lines.Add($"{Loc.T("Files")}: {Node.FileCount.ToString("N0", c)} · {Loc.T("Folders")}: {Node.DirectoryCount.ToString("N0", c)}");
            }

            if (Node.Modified != default)
            {
                lines.Add($"{Loc.T("Modified")}: {Node.Modified.ToLocalTime().ToString("g", c)}");
            }

            if (Node.Flags.HasFlag(NodeFlags.ReparsePoint)) lines.Add(Loc.T("HintLink"));
            if (Node.Flags.HasFlag(NodeFlags.CloudPlaceholder)) lines.Add(Loc.T("HintCloud"));
            if (Node.Flags.HasFlag(NodeFlags.AccessDenied)) lines.Add(Loc.T("HintDenied"));
            if (Node.Flags.HasFlag(NodeFlags.ReadError)) lines.Add(Loc.T("HintReadError"));
            return string.Join(Environment.NewLine, lines);
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (Set(ref _isExpanded, value) && value)
            {
                EnsureLoaded();
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value) && value && Node is not null)
            {
                _onSelected?.Invoke(Node);
            }
        }
    }

    private void EnsureLoaded()
    {
        if (_loaded || Node is null || Children is null)
        {
            return;
        }

        _loaded = true;
        var kids = Node.Children;
        var take = Math.Min(kids.Count, MaxChildren);
        var list = new List<NodeViewModel>(take + 1);
        for (var i = 0; i < take; i++)
        {
            list.Add(new NodeViewModel(kids[i], Node.Size, false, _onSelected!));
        }

        if (kids.Count > take)
        {
            list.Add(new NodeViewModel(string.Format(Loc.Instance.Culture, Loc.T("MoreItems"), kids.Count - take)));
        }

        Children = new ObservableCollection<NodeViewModel>(list);
        Raise(nameof(Children));
    }
}

public sealed class LegendItem : ViewModelBase
{
    private readonly string? _key;
    private readonly string? _literal;

    private LegendItem(string? key, string? literal, System.Windows.Media.Brush brush)
    {
        _key = key;
        _literal = literal;
        Brush = brush;
    }

    /// <summary>A legend entry whose text is looked up in the current language.</summary>
    public LegendItem(string labelKey, System.Windows.Media.Brush brush)
        : this(labelKey, null, brush)
    {
    }

    /// <summary>A legend entry with a fixed text (e.g. a user name).</summary>
    public static LegendItem Literal(string text, System.Windows.Media.Brush brush) => new(null, text, brush);

    public System.Windows.Media.Brush Brush { get; }

    public string Label => _literal ?? Loc.T(_key ?? string.Empty);

    public void Refresh() => Raise(nameof(Label));
}
