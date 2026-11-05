using System.Windows;
using System.Windows.Controls;
using Spaceman.Wpf.ViewModels;

namespace Spaceman.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        TreemapView.NodeClicked += (_, node) => _viewModel.OnTreemapClicked(node);
        TreemapView.NodeActivated += (_, node) => _viewModel.OnTreemapActivated(node);

        // Registered here (not as EventSetter in the XAML style): event handlers inside styles
        // break the generated XAML connector.
        FolderTree.AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler(TreeItem_Selected));
    }

    private static void TreeItem_Selected(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem item)
        {
            item.BringIntoView();
        }
    }
}
