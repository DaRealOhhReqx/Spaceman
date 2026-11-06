using System.Windows;
using Spaceman.Core.Scanning;
using Spaceman.Wpf.Services;

namespace Spaceman.Wpf;

public partial class ErrorsWindow : Window
{
    public ErrorsWindow(IEnumerable<ScanError> errors)
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);
        ErrorList.ItemsSource = errors.ToList();
    }
}
