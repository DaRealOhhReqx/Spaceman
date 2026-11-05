using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Spaceman.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Show and log unexpected errors instead of silently closing, so they can be reported.
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spaceman");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), $"{DateTime.Now:O}{Environment.NewLine}{e.Exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // Logging must not throw.
        }

        MessageBox.Show(e.Exception.ToString(), "Spaceman", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
