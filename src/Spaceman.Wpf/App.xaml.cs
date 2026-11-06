using System.IO;
using System.Windows;
using System.Windows.Threading;
using Spaceman.Wpf.Services;

namespace Spaceman.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);

        // "Spaceman.exe --selftest <folder>": run the main features without a window (used by the build).
        if (e.Args.Length >= 2 && e.Args[0] == "--selftest")
        {
            var code = SelfTest.Run(e.Args[1]);
            Environment.ExitCode = code;
            Shutdown(code);
            return;
        }

        new MainWindow().Show();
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
