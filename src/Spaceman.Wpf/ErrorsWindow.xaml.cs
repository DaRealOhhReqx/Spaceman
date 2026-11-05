using System.Windows;
using Spaceman.Core.Scanning;

namespace Spaceman.Wpf;

public partial class ErrorsWindow : Window
{
    public ErrorsWindow(IEnumerable<ScanError> errors)
    {
        InitializeComponent();
        ErrorList.ItemsSource = errors.ToList();
    }
}
