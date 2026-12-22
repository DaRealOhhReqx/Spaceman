using System.IO;
using System.Reflection;
using System.Text;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Reporting;
using Spaceman.Core.Scanning;
using Spaceman.Core.Scanning.Mft;
using Spaceman.Core.Storage;
using Spaceman.Wpf.Controls;
using Spaceman.Wpf.Localization;

namespace Spaceman.Wpf.Services;

/// <summary>
/// <c>Spaceman.exe --selftest &lt;folder&gt;</c> runs the main features once without opening a window and writes
/// <c>selftest.txt</c> into the folder. The build uses it to check the published single-file exe and the installed
/// program, where the bundled native libraries (SQLite, PDF) must work too.
/// </summary>
internal static class SelfTest
{
    private sealed class SkipException : Exception
    {
        public SkipException(string message)
            : base(message)
        {
        }
    }

    public static int Run(string outputDirectory)
    {
        var lines = new List<string>();
        var failed = false;

        void Check(string name, Action action)
        {
            try
            {
                action();
                lines.Add("OK   " + name);
            }
            catch (SkipException ex)
            {
                lines.Add($"SKIP {name}: {ex.Message}");
            }
            catch (Exception ex)
            {
                failed = true;
                lines.Add($"FAIL {name}: {ex}");
            }
        }

        try
        {
            Directory.CreateDirectory(outputDirectory);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        // Framework parts WPF only loads later: Accessibility when a menu or popup opens while an accessibility
        // client is active, the tracing assembly when the program shuts down. They must be loadable from the package.
        Check("framework assemblies loaded on demand", () =>
        {
            foreach (var name in new[] { "Accessibility", "System.Diagnostics.Tracing", "UIAutomationProvider", "UIAutomationTypes", "UIAutomationClient" })
            {
                var assembly = Assembly.Load(new AssemblyName(name));
                Require(assembly.GetName().Name == name, "loaded " + assembly.FullName + " for " + name);
            }
        });

        var data = Path.Combine(outputDirectory, "data");
        ScanResult? scan = null;
        DuplicateResult? duplicates = null;

        Check("scan", () =>
        {
            Directory.CreateDirectory(Path.Combine(data, "sub"));
            var shared = Bytes(200 * 1024, 1);
            File.WriteAllBytes(Path.Combine(data, "a.bin"), shared);
            File.WriteAllBytes(Path.Combine(data, "b.bin"), shared);
            File.WriteAllBytes(Path.Combine(data, "sub", "c.bin"), shared);
            File.WriteAllBytes(Path.Combine(data, "unique.bin"), Bytes(300 * 1024, 2));
            File.WriteAllText(Path.Combine(data, "tiny.txt"), "hello");

            scan = new DiskScanner().ScanAsync(data).GetAwaiter().GetResult();
            Require(scan.Root.FileCount == 5, $"expected 5 files, found {scan.Root.FileCount}");
            Require(scan.Root.Size == 3 * 200 * 1024 + 300 * 1024 + 5, $"unexpected total size {scan.Root.Size}");
        });

        Check("save and load a scan (SQLite)", () =>
        {
            var current = Need(scan);
            var file = Path.Combine(outputDirectory, "scan.spaceman");
            ScanStore.Save(file, current);
            var loaded = ScanStore.Load(file);
            Require(loaded.Root.Size == current.Root.Size && loaded.Root.FileCount == current.Root.FileCount, "the loaded scan differs");
        });

        Check("find duplicates (checksum cache in SQLite)", () =>
        {
            var current = Need(scan);
            using var cache = new SqliteHashCache(Path.Combine(outputDirectory, "hashcache.db"));
            duplicates = DuplicateFinder.FindAsync(
                Analyzer.Files(current.Root), new DuplicateFinderOptions { MinSize = 1, Cache = cache }).GetAwaiter().GetResult();
            Require(duplicates.Groups.Count == 1 && duplicates.Groups[0].Files.Count == 3, "expected one group of three identical files");
        });

        Check("report as Excel and PDF (with treemap picture)", () =>
        {
            var current = Need(scan);
            var groups = duplicates?.Groups ?? Array.Empty<DuplicateGroup>();
            var plan = CleanupPlanner.Plan(groups, new CleanupOptions());
            var picture = TreemapImage.RenderPng(current.Root, 800, 450, TreemapColorMode.Type, AgeBasis.Modified, null);
            var report = ReportBuilder.Build(
                new ReportOptions
                {
                    Scope = current.Root,
                    Source = current.Source,
                    ScannedAtUtc = current.StartedUtc,
                    ScanDuration = current.Duration,
                    DuplicateGroups = groups,
                    DuplicatePlan = plan,
                    TreemapPng = picture,
                    Culture = Loc.Instance.Culture,
                },
                Loc.T);

            var excel = Path.Combine(outputDirectory, "selftest-report.xlsx");
            var pdf = Path.Combine(outputDirectory, "selftest-report.pdf");
            ExcelExporter.Export(excel, report);
            PdfExporter.Export(pdf, report);
            RequireFile(excel, "PK");
            RequireFile(pdf, "%PDF-");
        });

        Check("fast scan (MFT)", () =>
        {
            // An old, stable folder: the fast scan reads what is already on the disk.
            var folder = Path.Combine(Environment.SystemDirectory, "drivers", "etc");
            var normal = new DiskScanner().ScanAsync(folder).GetAwaiter().GetResult();
            var outcome = MftScanner.TryScan(folder, null, CancellationToken.None);
            if (outcome.Result is null)
            {
                if (outcome.Reason == MftFallbackReason.NotElevated)
                {
                    throw new SkipException("needs administrator rights");
                }

                throw new InvalidOperationException($"not possible: {outcome.Reason} {outcome.Detail}");
            }

            Require(
                outcome.Result.Root.FileCount == normal.Root.FileCount && outcome.Result.Root.Size == normal.Root.Size,
                $"fast scan {outcome.Result.Root.FileCount} files / {outcome.Result.Root.Size} bytes, normal scan {normal.Root.FileCount} / {normal.Root.Size}");
        });

        lines.Add(failed ? "RESULT FAILED" : "RESULT PASSED");
        try
        {
            File.WriteAllLines(Path.Combine(outputDirectory, "selftest.txt"), lines);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        return failed ? 1 : 0;
    }

    private static T Need<T>(T? value)
        where T : class =>
        value ?? throw new SkipException("an earlier step failed");

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void RequireFile(string path, string magic)
    {
        var bytes = File.ReadAllBytes(path);
        Require(bytes.Length > 2000, $"{Path.GetFileName(path)} is too small ({bytes.Length} bytes)");
        Require(Encoding.ASCII.GetString(bytes, 0, magic.Length) == magic, $"{Path.GetFileName(path)} has the wrong file header");
    }

    private static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }
}
