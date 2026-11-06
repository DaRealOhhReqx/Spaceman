using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spaceman.Wpf.ViewModels;
using Spaceman.Wpf.Services;

namespace Spaceman.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);
        DataContext = _viewModel;
        TreemapView.NodeClicked += (_, node) => _viewModel.OnTreemapClicked(node);
        TreemapView.NodeActivated += (_, node) => _viewModel.OnTreemapActivated(node);

        // Deleted files: the spaceman sweeps them off the map. Showing another folder ends the sweeping.
        TreemapView.Swept += (_, e) => SpacemanView.Sweep(e);
        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.TreemapRoot))
            {
                SpacemanView.CancelSweep();
            }
        };

        // Registered here (not as EventSetter in the XAML style): event handlers inside styles
        // break the generated XAML connector.
        FolderTree.AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler(TreeItem_Selected));

        foreach (var grid in new[] { LargestGrid, OldGrid, DuplicatesGrid })
        {
            grid.MouseDoubleClick += FileGrid_MouseDoubleClick;
            grid.PreviewMouseRightButtonDown += FileGrid_PreviewMouseRightButtonDown;
            grid.PreviewKeyDown += FileGrid_PreviewKeyDown;
        }

        FolderTree.PreviewKeyDown += FolderTree_PreviewKeyDown;
    }

    /// <summary>A menu button: a normal click opens its menu right below it.</summary>
    private void DropDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.DataContext = button.DataContext;
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private static void TreeItem_Selected(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem item)
        {
            item.BringIntoView();
        }
    }

    /// <summary>Double click on a file in a list: show it in the tree and the treemap.</summary>
    private void FileGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid
            && FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is not null
            && grid.SelectedItem is INodeItem { Node: { } node })
        {
            _viewModel.GoTo(node);
        }
    }

    /// <summary>A right click selects the row under the mouse, so the context menu acts on it.</summary>
    private static void FileGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid && FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is { } row)
        {
            if (!row.IsSelected)
            {
                grid.SelectedItem = row.Item; // inside a multi-selection the selection stays, so the menu acts on all of it
            }
        }
    }

    private static void FileGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && sender is DataGrid grid)
        {
            DeleteWithKeyboard(grid.SelectedItems, e);
        }
    }

    private static void FolderTree_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && sender is TreeView tree)
        {
            DeleteWithKeyboard(tree.SelectedItem, e);
        }
    }

    /// <summary>Del moves the selected files to the recycle bin, Shift+Del deletes them for good (both ask first).</summary>
    private static void DeleteWithKeyboard(object? selection, KeyEventArgs e)
    {
        var permanent = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var command = permanent ? NodeViewModel.DeletePermanentlyCommand : NodeViewModel.DeleteToRecycleCommand;
        if (command.CanExecute(selection))
        {
            command.Execute(selection);
            e.Handled = true;
        }
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null)
        {
            if (element is T match)
            {
                return match;
            }

            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return null;
    }
}
