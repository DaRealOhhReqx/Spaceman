using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Spaceman.Core.Model;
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
    }

    private void TreeItem_Selected(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem item && ReferenceEquals(e.OriginalSource, item))
        {
            item.BringIntoView();
        }
    }

    private static Node? NodeOf(object sender) =>
        ((sender as FrameworkElement)?.DataContext as NodeViewModel)?.Node;

    private void OpenInExplorer_Click(object sender, RoutedEventArgs e)
    {
        var node = NodeOf(sender);
        if (node is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{node.FullPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Spaceman", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        var node = NodeOf(sender);
        if (node is null)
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
            MessageBox.Show(ex.Message, "Spaceman", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
