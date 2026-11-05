using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spaceman.Wpf.ViewModels;

namespace Spaceman.Wpf.Tests;

/// <summary>
/// Starts the real main window, scans a sample folder and renders screenshots. Catches XAML load errors,
/// binding/template crashes and layout problems that unit tests of the core cannot see.
/// Everything runs in ONE test on one STA thread: WPF allows only one Application per process.
/// </summary>
public sealed class MainWindowSmokeTest
{
    [Fact]
    public void MainWindow_Loads_Scans_And_Renders()
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Run();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static void Run()
    {
        var sample = CreateSampleFolder();
        var shots = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(shots);

        try
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var window = new MainWindow
            {
                Width = 1300,
                Height = 800,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 0,
                Top = 0,
                ShowInTaskbar = false,
            };
            window.Show();
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Screenshot(window, Path.Combine(shots, "1-start-de.png"));

            var vm = Assert.IsType<MainViewModel>(window.DataContext);
            vm.ScanPath = sample;

            // Run the command from inside the dispatcher loop, like a button click would: the async
            // continuation then returns to the UI thread (outside a frame there is no sync context).
            window.Dispatcher.BeginInvoke(() => vm.ScanCommand.Execute(null));
            Pump(() => false, TimeSpan.FromMilliseconds(100));
            Pump(() => !vm.IsScanning && vm.TreeRoots.Count > 0, TimeSpan.FromSeconds(60));
            Assert.False(vm.IsScanning, "Scan did not finish. Status: " + vm.StatusText);
            Assert.True(vm.TreeRoots.Count == 1, $"Tree is empty after scan. Status: {vm.StatusText}");
            Assert.NotNull(vm.TreemapRoot);
            Assert.True(vm.TreemapRoot!.Size > 0, "Scanned size is 0. Status: " + vm.StatusText);

            Pump(() => false, TimeSpan.FromMilliseconds(500));
            Screenshot(window, Path.Combine(shots, "2-scanned-de.png"));

            // Open the first subfolder like a double click in the treemap would.
            var firstFolder = vm.TreemapRoot.Children.First(c => c.IsDirectory);
            vm.OnTreemapActivated(firstFolder);
            Pump(() => false, TimeSpan.FromMilliseconds(500));
            Assert.Same(firstFolder, vm.TreemapRoot);
            Screenshot(window, Path.Combine(shots, "3-subfolder-de.png"));

            vm.UpCommand.Execute(null);
            vm.LanguageIndex = 1;
            Pump(() => false, TimeSpan.FromMilliseconds(500));
            Screenshot(window, Path.Combine(shots, "4-english.png"));

            vm.LanguageIndex = 0;
            window.Close();
        }
        finally
        {
            try
            {
                Directory.Delete(sample, true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static string CreateSampleFolder()
    {
        var root = Directory.CreateTempSubdirectory("spaceman-ui-").FullName;
        var random = new Random(42);

        void File(string relative, int kb)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var bytes = new byte[kb * 1024];
            random.NextBytes(bytes);
            System.IO.File.WriteAllBytes(path, bytes);
        }

        File(@"Fotos\urlaub\strand1.jpg", 900);
        File(@"Fotos\urlaub\strand2.jpg", 700);
        File(@"Fotos\urlaub\strand3.png", 400);
        File(@"Fotos\familie\geburtstag.jpg", 600);
        File(@"Videos\film.mp4", 4000);
        File(@"Videos\clip.mkv", 1500);
        File(@"Musik\album\lied1.mp3", 300);
        File(@"Musik\album\lied2.flac", 800);
        File(@"Archive\backup.zip", 2500);
        File(@"Archive\alt.7z", 500);
        File(@"Dokumente\bericht.pdf", 350);
        File(@"Dokumente\notizen.txt", 20);
        File(@"Dokumente\tabelle.xlsx", 120);
        File(@"Programme\tool.exe", 650);
        File(@"Programme\lib.dll", 200);
        File(@"Code\main.cs", 30);
        File(@"Code\config.json", 8);
        File(@"zufall.bin", 150);
        return root;
    }

    private static void Pump(Func<bool> done, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        do
        {
            DoEvents();
            if (done())
            {
                return;
            }

            Thread.Sleep(20);
        }
        while (watch.Elapsed < timeout);
    }

    private static void DoEvents()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new DispatcherOperationCallback(_ =>
            {
                frame.Continue = false;
                return null;
            }),
            null);
        Dispatcher.PushFrame(frame);
    }

    private static void Screenshot(Window window, string path)
    {
        window.UpdateLayout();
        var width = (int)window.ActualWidth;
        var height = (int)window.ActualHeight;
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(path);
        encoder.Save(stream);
    }
}
