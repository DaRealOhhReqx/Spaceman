using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Network;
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
            // The real App class, so the theme resources (dark controls, space brushes) are loaded like in the program.
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
            Spaceman.Wpf.Controls.SpacemanOverlay.ForceAnimations = true; // the build server may have animations turned off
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

            // A bigger still picture of the background (moon) and the spaceman waiting on the moon.
            var sky = new System.Windows.Controls.Grid { Width = 900, Height = 420 };
            sky.Children.Add(new Spaceman.Wpf.Controls.StarField());
            var waiting = new Spaceman.Wpf.Controls.SpacemanOverlay { Margin = new Thickness(80, 90, 320, 30) };
            sky.Children.Add(waiting);
            sky.Measure(new Size(900, 420));
            sky.Arrange(new Rect(0, 0, 900, 420));
            waiting.Settle();
            sky.UpdateLayout();
            SaveVisual(sky, 900, 420, Path.Combine(shots, "18-moon.png"));

            var vm = Assert.IsType<MainViewModel>(window.DataContext);
            vm.ScanPath = sample;
            vm.ReadOwners = true;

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

            // --- Phase 2: analysis tabs ---
            var analysis = vm.Analysis;
            Pump(() => !analysis.IsBusy && analysis.LargestFiles.Count > 0, TimeSpan.FromSeconds(30));
            Assert.Equal(18, analysis.LargestFiles.Count);
            Assert.Equal("film.mp4", analysis.LargestFiles[0].Name);
            Assert.Contains(analysis.Types, t => t.Stat.Extension == ".jpg" && t.Stat.Count == 3);
            Assert.Equal(6, analysis.Ages.Count);
            Assert.Equal(15, analysis.Ages.Single(a => a.Stat.Bucket == AgeBucket.Under1Month).Stat.Count);
            Assert.Equal(3, analysis.Ages.Single(a => a.Stat.Bucket == AgeBucket.Over3Years).Stat.Count);
            Assert.Equal(3, analysis.OldFiles.Count); // default threshold: older than 1 year

            for (var tab = 0; tab < 4; tab++)
            {
                analysis.SelectedTab = tab;
                Pump(() => false, TimeSpan.FromMilliseconds(400));
                Screenshot(window, Path.Combine(shots, $"5-tab{tab}-de.png"));
            }

            // Filters: images only, then a text search
            analysis.SelectedTab = 0;
            analysis.TypeFilterIndex = 2; // Images
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));
            Assert.Equal(4, analysis.LargestFiles.Count);
            Assert.All(analysis.LargestFiles, r => Assert.Contains(r.Node!.Extension, new[] { ".jpg", ".png" }));
            analysis.TypeFilterIndex = 0;
            analysis.SearchText = "strand";
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));
            Assert.Equal(3, analysis.LargestFiles.Count);
            analysis.SearchText = string.Empty;
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));

            // Scope "current folder" follows the treemap folder
            analysis.ScopeIndex = 1;
            vm.GoTo(vm.TreemapRoot!.Children.First(c => c.IsDirectory && c.Name == "Fotos"));
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));
            Assert.Equal(4, analysis.LargestFiles.Count);
            analysis.ScopeIndex = 0;
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));

            // Jump from a list row to the file
            var target = analysis.OldFiles[0].Node!;
            vm.GoTo(target);
            Assert.Same(target.Parent, vm.TreemapRoot);
            Assert.Same(target, vm.SelectedNode);

            // Treemap colored by age
            vm.GoTo(vm.TreemapRoot!.Parent ?? vm.TreemapRoot);
            vm.ColorModeIndex = 1;
            Pump(() => false, TimeSpan.FromMilliseconds(500));
            Screenshot(window, Path.Combine(shots, "6-color-by-age.png"));

            // --- Phase 3: owners ---
            Assert.True(analysis.HasOwners, "Owners were not read");
            Assert.NotEmpty(analysis.Owners);
            Assert.True(analysis.OwnerChoices.Count >= 2, "Owner filter has no owners");
            Assert.All(analysis.LargestFiles, r => Assert.False(string.IsNullOrEmpty(r.OwnerText)));

            analysis.SelectedTab = 4;
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Screenshot(window, Path.Combine(shots, "8-tab-owners.png"));

            vm.ColorModeIndex = 2;
            Pump(() => analysis.OwnerLegend.Count > 0, TimeSpan.FromSeconds(15));
            Assert.NotEmpty(analysis.OwnerLegend);
            Assert.NotEmpty(analysis.OwnerBrushes);
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Assert.Contains(vm.Legend, l => l.Label == analysis.OwnerLegend[0].Name);
            Screenshot(window, Path.Combine(shots, "9-color-by-owner.png"));

            analysis.OwnerFilterIndex = 1;
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));
            Assert.True(analysis.LargestFiles.Count > 0, "Owner filter removed every file");
            analysis.OwnerFilterIndex = 0;
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));
            Assert.Equal(18, analysis.LargestFiles.Count);
            vm.ColorModeIndex = 0;

            // The two network dialogs must at least load (XAML errors would crash here)
            var credentials = new CredentialsWindow(@"DOM\user") { Owner = window };
            credentials.Show();
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Screenshot(credentials, Path.Combine(shots, "10-credentials.png"));
            credentials.Close();

            var emptyShares = new SharesWindow(string.Empty, null, null) { Owner = window };
            emptyShares.Show();
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Screenshot(emptyShares, Path.Combine(shots, "11-shares-empty.png"));
            emptyShares.Close();

            // The program's own message box: it is modal, so the screenshot is taken from inside its message loop.
            SpaceMessageBox? seenBox = null;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                seenBox = Application.Current.Windows.OfType<SpaceMessageBox>().FirstOrDefault();
                if (seenBox is not null)
                {
                    Screenshot(seenBox, Path.Combine(shots, "15-message-box.png"));
                    seenBox.Close(); // like the X of the window: counts as "No"
                }
            }));
            var boxAnswer = SpaceMessageBox.Show(
                "Diese 3 Dateien werden in den Papierkorb verschoben:\n\nC:\\Daten\\film.mp4  (3,91 MB)\nC:\\Daten\\backup.zip  (2,44 MB)\nC:\\Daten\\clip.mkv  (1,46 MB)\n\nFortfahren?",
                "Dateien löschen",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            Assert.NotNull(seenBox);
            Assert.Equal(MessageBoxResult.No, boxAnswer);

            // Export data for every tab can be built
            for (var tab = 0; tab < 5; tab++)
            {
                analysis.SelectedTab = tab;
                var export = analysis.BuildExport();
                Assert.NotNull(export);
                Assert.NotEmpty(export!.Value.Rows);
            }

            vm.LanguageIndex = 1;
            Pump(() => false, TimeSpan.FromMilliseconds(600));
            Pump(() => !analysis.IsBusy, TimeSpan.FromSeconds(30));
            Screenshot(window, Path.Combine(shots, "7-english.png"));

            // The owner filter must still show its entry after the list was translated (it used to stay empty).
            var ownerBox = Assert.IsType<System.Windows.Controls.ComboBox>(window.FindName("OwnerFilterBox"));
            Assert.Equal(0, ownerBox.SelectedIndex);
            Assert.Equal("All owners", ownerBox.SelectedItem as string);

            vm.LanguageIndex = 0;
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Assert.Equal("Alle Besitzer", ownerBox.SelectedItem as string);

            // --- Phase 4: find duplicates, preview, clean up ---
            var dupDir = CreateDuplicateSample();
            var dupLogs = dupDir + "-logs";
            var dupRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dupDir));
            try
            {
                vm.ScanPath = dupDir;
                window.Dispatcher.BeginInvoke(() => vm.ScanCommand.Execute(null));
                Pump(() => false, TimeSpan.FromMilliseconds(100));
                Pump(() => false, TimeSpan.FromMilliseconds(500));
                if (vm.IsScanRunning)
                {
                    Screenshot(window, Path.Combine(shots, "17-scanning.png")); // the spaceman with his radar
                }
                Pump(() => !vm.IsScanning && vm.TreemapRoot?.FullPath == dupRoot, TimeSpan.FromSeconds(60));
                Assert.Equal(dupRoot, vm.TreemapRoot?.FullPath);
                Assert.Equal(9, vm.TreemapRoot!.FileCount);

                var duplicates = vm.Duplicates;
                duplicates.CacheFactory = () => null;
                duplicates.Confirm = (_, _) => true;
                duplicates.Notify = (_, _) => { };
                duplicates.LogDirectory = dupLogs;
                duplicates.MinSizeIndex = 0; // 100 KB: the two 10 KB files are ignored
                analysis.SelectedTab = 5;

                window.Dispatcher.BeginInvoke(() => duplicates.FindCommand.Execute(null));
                Pump(() => false, TimeSpan.FromMilliseconds(100));
                Pump(() => !duplicates.IsBusy && duplicates.HasResults, TimeSpan.FromSeconds(60));
                Assert.True(duplicates.HasResults, "No duplicates found. " + duplicates.ProgressText);
                Assert.Equal(5, duplicates.Rows.Count);
                Assert.Equal(2, duplicates.Rows.Count(r => r.Action == DuplicateRowAction.Keep));
                Assert.Equal(3, duplicates.Rows.Count(r => r.Action == DuplicateRowAction.Delete));
                Assert.Contains(duplicates.Rows, r => r.Action == DuplicateRowAction.Keep && r.Name == "a.bin");
                Assert.Contains(duplicates.Rows, r => r.Action == DuplicateRowAction.Keep && r.Name == "song.bin");
                Pump(() => false, TimeSpan.FromMilliseconds(400));
                Screenshot(window, Path.Combine(shots, "13-duplicates.png"));

                // Reports as Excel and PDF, with the current scope, the treemap picture and the duplicate list
                var xlsx = Path.Combine(shots, "sample-report.xlsx");
                var pdf = Path.Combine(shots, "sample-report.pdf");
                // Started from inside the dispatcher loop like a button click, so the end of the export (status text,
                // busy flag) runs on the UI thread again and the window shows it.
                Task? excelTask = null;
                window.Dispatcher.BeginInvoke(() => excelTask = vm.ExportReportAsync(xlsx));
                Pump(() => excelTask is { IsCompleted: true }, TimeSpan.FromSeconds(120));
                excelTask!.GetAwaiter().GetResult();
                Task? pdfTask = null;
                window.Dispatcher.BeginInvoke(() => pdfTask = vm.ExportReportAsync(pdf));
                Pump(() => pdfTask is { IsCompleted: true }, TimeSpan.FromSeconds(120));
                pdfTask!.GetAwaiter().GetResult();
                Assert.False(vm.IsScanning, "Still busy after the reports");
                Assert.True(new FileInfo(xlsx).Length > 5000, "Excel report is missing or empty. " + vm.StatusText);
                Assert.True(new FileInfo(pdf).Length > 5000, "PDF report is missing or empty. " + vm.StatusText);
                Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(xlsx), 0, 2));
                Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdf), 0, 5));
                using (var workbook = new ClosedXML.Excel.XLWorkbook(xlsx))
                {
                    var sheets = workbook.Worksheets.Select(w => w.Name).ToList();
                    Assert.Contains("Zusammenfassung", sheets);
                    Assert.Contains("Duplikate", sheets);
                    Assert.Equal(1, workbook.Worksheet("Zusammenfassung").Pictures.Count); // the treemap
                }

                // Another rule changes the preview, but nothing is touched yet
                duplicates.RuleIndex = 1; // newest copy stays
                Assert.Contains(duplicates.Rows, r => r.Action == DuplicateRowAction.Keep && r.Name == "a_old_copy.bin");
                Assert.Equal(9, Directory.GetFiles(dupDir, "*", SearchOption.AllDirectories).Length);
                duplicates.RuleIndex = 0;

                // Clean up for real (permanently: these are temporary files)
                duplicates.DeleteModeIndex = 1;
                window.Dispatcher.BeginInvoke(() => duplicates.CleanupCommand.Execute(null));
                Pump(() => false, TimeSpan.FromMilliseconds(100));
                Pump(() => duplicates.LastReport is not null && !duplicates.IsBusy, TimeSpan.FromSeconds(60));
                Assert.NotNull(duplicates.LastReport);
                Assert.Equal(3, duplicates.LastReport!.DeletedCount);
                Assert.Equal(0, duplicates.LastReport.FailedCount + duplicates.LastReport.SkippedCount);
                Assert.False(duplicates.HasResults);
                Assert.Equal(6, vm.TreemapRoot!.FileCount); // the tree was updated without a new scan
                Assert.Equal(6, Directory.GetFiles(dupDir, "*", SearchOption.AllDirectories).Length);
                Assert.True(File.Exists(Path.Combine(dupDir, "Fotos", "urlaub", "a.bin")));
                Assert.True(File.Exists(Path.Combine(dupDir, "Musik", "song.bin")));
                Assert.False(File.Exists(Path.Combine(dupDir, "Backup", "a_copy.bin")));
                Assert.NotNull(duplicates.LastLogPath);
                Assert.Equal(4, File.ReadAllLines(duplicates.LastLogPath!).Length); // header + three files
                Pump(() => false, TimeSpan.FromMilliseconds(500));
                Screenshot(window, Path.Combine(shots, "14-after-cleanup.png"));

                // Delete single files by hand (what the context menu does after the confirmation)
                vm.Notify = (_, _) => { };
                vm.LogDirectory = dupLogs;
                var readOnlyPath = Path.Combine(dupDir, "unique.bin");
                File.SetAttributes(readOnlyPath, FileAttributes.ReadOnly);
                var uniqueNode = vm.TreemapRoot!.Children.Single(c => c.Name == "unique.bin");
                var filesBefore = vm.TreemapRoot.FileCount;
                var sizeBefore = vm.TreemapRoot.Size;
                // Started from inside the dispatcher loop, like a menu click: the rest of the method then runs on the UI thread.
                Task? deleteTask = null;
                window.Dispatcher.BeginInvoke(() => deleteTask = vm.DeleteFilesAsync(new[] { uniqueNode }, toRecycleBin: false));
                Pump(() => deleteTask is { IsCompleted: true }, TimeSpan.FromSeconds(60));
                deleteTask!.GetAwaiter().GetResult();
                Assert.False(vm.IsScanning, "Still busy after deleting");
                Assert.Contains("gelöscht", vm.StatusText);

                // The spaceman sweeps the deleted file off the map (two moments of the animation).
                var overlay = Assert.IsType<Spaceman.Wpf.Controls.SpacemanOverlay>(window.FindName("SpacemanView"));
                Assert.True(overlay.IsSweeping, "The spaceman did not start sweeping the deleted file away");
                Pump(() => false, TimeSpan.FromMilliseconds(700));
                Screenshot(window, Path.Combine(shots, "16-sweep-a.png"));
                Pump(() => false, TimeSpan.FromMilliseconds(500));
                Screenshot(window, Path.Combine(shots, "16-sweep-b.png"));
                Pump(() => !overlay.IsSweeping, TimeSpan.FromSeconds(25)); // the build server draws without a graphics card
                Assert.False(overlay.IsSweeping, "The sweeping did not end");

                Assert.False(File.Exists(readOnlyPath), "The read-only file was not deleted");
                Assert.Equal(filesBefore - 1, vm.TreemapRoot!.FileCount);
                Assert.Equal(sizeBefore - uniqueNode.Size, vm.TreemapRoot.Size);
                Assert.NotNull(vm.LastDeletionLog);

                var noteNode = vm.TreemapRoot.Children.Single(c => c.Name == "notes1.txt");
                Task? recycleTask = null;
                window.Dispatcher.BeginInvoke(() => recycleTask = vm.DeleteFilesAsync(new[] { noteNode }, toRecycleBin: true));
                Pump(() => recycleTask is { IsCompleted: true }, TimeSpan.FromSeconds(60));
                recycleTask!.GetAwaiter().GetResult();
                Assert.False(File.Exists(Path.Combine(dupDir, "notes1.txt")), "The file is still there after moving it to the recycle bin");
                Assert.Equal(filesBefore - 2, vm.TreemapRoot.FileCount);
            }
            finally
            {
                foreach (var folder in new[] { dupDir, dupLogs })
                {
                    try
                    {
                        Directory.Delete(folder, true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }

            // --- Phase 5: fast scan via the master file table (the CI build runs with administrator rights) ---
            if (vm.IsElevated)
            {
                var before = vm.CurrentResult;
                vm.ReadOwners = false;
                vm.UseMft = true;
                vm.ScanPath = sample;
                window.Dispatcher.BeginInvoke(() => vm.ScanCommand.Execute(null));
                Pump(() => false, TimeSpan.FromMilliseconds(100));
                Pump(() => !vm.IsScanning && !ReferenceEquals(vm.CurrentResult, before), TimeSpan.FromSeconds(120));
                Assert.False(vm.IsScanning, vm.StatusText);
                Assert.Equal(Spaceman.Core.Scanning.ScanMode.Mft, vm.CurrentResult!.Mode);
                Assert.Contains("MFT", vm.StatusText);
                Assert.True(vm.TreemapRoot!.FileCount > 0);

                // The fast scan cannot read owners: the normal scan runs and the status says why.
                before = vm.CurrentResult;
                vm.ReadOwners = true;
                window.Dispatcher.BeginInvoke(() => vm.ScanCommand.Execute(null));
                Pump(() => false, TimeSpan.FromMilliseconds(100));
                Pump(() => !vm.IsScanning && !ReferenceEquals(vm.CurrentResult, before), TimeSpan.FromSeconds(120));
                Assert.Equal(Spaceman.Core.Scanning.ScanMode.Standard, vm.CurrentResult!.Mode);
                Assert.Contains("nicht möglich", vm.StatusText);
                Assert.Equal(18, vm.TreemapRoot!.FileCount);

                vm.ReadOwners = false;
                vm.UseMft = false;
            }
            else
            {
                Assert.False(Environment.GetEnvironmentVariable("CI") == "true", "The CI build is expected to run with administrator rights.");
            }

            // --- a real UNC path (the CI workflow shares a local folder as \\localhost\spaceman-test) ---
            var unc = Environment.GetEnvironmentVariable("SPACEMAN_TEST_UNC");
            if (!string.IsNullOrEmpty(unc))
            {
                var shareDialog = new SharesWindow(NetworkPaths.GetServer(unc)!, null, null) { Owner = window };
                shareDialog.Show();
                Pump(() => shareDialog.ShareCount > 0, TimeSpan.FromSeconds(30));
                Assert.True(shareDialog.ShareCount > 0, "Share list is empty. Status: " + shareDialog.Status);
                Screenshot(shareDialog, Path.Combine(shots, "11-shares.png"));
                shareDialog.Close();

                vm.ScanPath = unc;
                window.Dispatcher.BeginInvoke(() => vm.ScanCommand.Execute(null));
                Pump(() => false, TimeSpan.FromMilliseconds(100));
                Pump(() => !vm.IsScanning && vm.TreemapRoot?.FullPath.StartsWith(@"\\") == true, TimeSpan.FromSeconds(60));
                Assert.False(vm.IsScanning, "UNC scan did not finish. Status: " + vm.StatusText);
                Assert.True(vm.TreemapRoot?.FullPath.StartsWith(@"\\") == true, "UNC scan failed. Status: " + vm.StatusText);
                Assert.Equal(50, vm.TreemapRoot!.FileCount);
                Assert.Equal(50_000, vm.TreemapRoot.Size);
                Pump(() => false, TimeSpan.FromMilliseconds(500));
                Screenshot(window, Path.Combine(shots, "12-unc-scan.png"));
            }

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

        // Make three files old, so the "old files" list has content.
        var old = DateTime.UtcNow.AddYears(-4);
        foreach (var relative in new[] { @"Archive\alt.7z", @"Dokumente\bericht.pdf", @"Videos\clip.mkv" })
        {
            System.IO.File.SetLastWriteTimeUtc(Path.Combine(root, relative), old);
        }

        return root;
    }

    /// <summary>Nine files: two groups of identical files (3 and 2 copies) and some that only look similar.</summary>
    private static string CreateDuplicateSample()
    {
        var root = Directory.CreateTempSubdirectory("spaceman-dup-").FullName;

        void Put(string relative, byte[] data, int year)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllBytes(path, data);
            System.IO.File.SetLastWriteTimeUtc(path, new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        byte[] Bytes(int length, int seed)
        {
            var bytes = new byte[length];
            new Random(seed).NextBytes(bytes);
            return bytes;
        }

        var photo = Bytes(300 * 1024, 1);
        Put(Path.Combine("Fotos", "urlaub", "a.bin"), photo, 2019);
        Put(Path.Combine("Backup", "a_copy.bin"), photo, 2021);
        Put(Path.Combine("Alt", "a_old_copy.bin"), photo, 2023);

        var song = Bytes(200 * 1024, 2);
        Put(Path.Combine("Musik", "song.bin"), song, 2020);
        Put(Path.Combine("Backup", "song_copy.bin"), song, 2022);

        Put("unique.bin", Bytes(300 * 1024, 3), 2020);

        var almost = (byte[])photo.Clone();
        almost[150 * 1024] ^= 0xFF; // same size, same start and end, different in the middle
        Put(Path.Combine("Backup", "almost.bin"), almost, 2021);

        var note = Bytes(10 * 1024, 4); // identical, but below the 100 KB minimum
        Put("notes1.txt", note, 2020);
        Put("notes2.txt", note, 2021);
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

    private static void SaveVisual(Visual visual, int width, int height, string path)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(path);
        encoder.Save(stream);
    }

    private static void Screenshot(Window window, string path)
    {
        window.UpdateLayout();

        // The title bar belongs to Windows, not to WPF: render the client area (the window's first visual child,
        // which also carries the window background) so the picture has the right size and nothing is missing at the bottom.
        Visual root = window;
        var width = (int)window.ActualWidth;
        var height = (int)window.ActualHeight;
        if (VisualTreeHelper.GetChildrenCount(window) > 0 && VisualTreeHelper.GetChild(window, 0) is FrameworkElement client)
        {
            root = client;
            width = (int)client.ActualWidth;
            height = (int)client.ActualHeight;
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(path);
        encoder.Save(stream);
    }
}
