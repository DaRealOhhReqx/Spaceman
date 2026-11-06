using ClosedXML.Excel;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Model;
using Spaceman.Core.Reporting;
using Spaceman.Core.Scanning;
using UglyToad.PdfPig;

namespace Spaceman.Core.Tests;

public sealed class ReportTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    // A valid 1x1 pixel PNG.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly string _dir = Directory.CreateTempSubdirectory("spaceman-report-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string Translate(string key) => key == "RepTruncated" ? "{0} of {1} rows" : key;

    private static readonly OwnerInfo[] Owners = { new("S-1", "alice"), new("S-2", "bob") };

    /// <summary>R/{pics/{a.jpg 500 (alice), b.png 300 (bob)}, docs/{c.pdf 200, d.txt 50}, e.zip 1000}</summary>
    private static Node SampleTree()
    {
        var root = new Node("R", true, null) { Modified = Now };
        var pics = Dir(root, "pics");
        var docs = Dir(root, "docs");
        File(pics, "a.jpg", 500, Now.AddDays(-2), 0);
        File(pics, "b.png", 300, Now.AddMonths(-3), 1);
        File(docs, "c.pdf", 200, Now.AddMonths(-8), 1);
        File(docs, "d.txt", 50, Now.AddYears(-2), -1);
        File(root, "e.zip", 1000, Now.AddYears(-5), 0);
        TreeAggregator.Aggregate(root);
        return root;
    }

    private static Node Dir(Node parent, string name)
    {
        var dir = new Node(name, true, parent) { Modified = Now };
        parent.AddChild(dir);
        return dir;
    }

    private static void File(Node parent, string name, long size, DateTime modified, int owner)
    {
        parent.AddChild(new Node(name, false, parent) { Size = size, Modified = modified, Created = modified, OwnerId = owner });
    }

    private static ReportOptions Options(Node root, Action<Func<ReportOptions>>? _ = null) => new()
    {
        Scope = root,
        Source = "R",
        ScannedAtUtc = Now,
        ScanDuration = TimeSpan.FromSeconds(1.5),
        ErrorCount = 2,
        OlderThanUtc = Now.AddYears(-1),
        TopCount = 100,
        Owners = Owners,
        Culture = System.Globalization.CultureInfo.InvariantCulture,
        TreemapPng = Png,
    };

    private static ReportData Report(Node? root = null, ReportOptions? options = null)
    {
        root ??= SampleTree();
        return ReportBuilder.Build(options ?? Options(root), Translate);
    }

    [Fact]
    public void Builder_CreatesTheExpectedTables()
    {
        var data = Report();

        Assert.Equal(
            new[] { "Folders", "TabLargest", "TabOld", "TabTypes", "TabAge", "TabOwners" },
            data.Tables.Select(t => t.Name).ToArray());
        Assert.Equal("RepTitle", data.Title);
        Assert.Contains(data.KeyFigures, p => p.Key == "RepErrors" && p.Value == "2");
        Assert.Contains(data.KeyFigures, p => p.Key == "Files" && p.Value == "5");
        Assert.Same(Png, data.TreemapPng);
    }

    [Fact]
    public void Builder_OmitsOwnersWithoutOwnerDataAndDuplicatesWithoutGroups()
    {
        var root = SampleTree();
        var data = ReportBuilder.Build(new ReportOptions { Scope = root, Source = "R" }, Translate);

        Assert.DoesNotContain(data.Tables, t => t.Name == "TabOwners");
        Assert.DoesNotContain(data.Tables, t => t.Name == "TabDuplicates");
    }

    [Fact]
    public void FoldersTable_ListsFoldersDepthFirstWithShares()
    {
        var table = Report().Tables.Single(t => t.Name == "Folders");

        Assert.Equal(3, table.Rows.Count); // R, pics (800), docs (250)
        Assert.Equal("R", table.Rows[0][0]);
        Assert.Equal(0L, table.Rows[0][1]);
        Assert.Equal(2050L, table.Rows[0][3]);
        Assert.Equal(100.0, (double)table.Rows[0][4]!, 6);
        Assert.EndsWith("pics", (string)table.Rows[1][0]!);
        Assert.Equal(1L, table.Rows[1][1]);
        Assert.Equal(800.0 / 2050 * 100, (double)table.Rows[1][4]!, 6);
        Assert.Equal(new[] { "Path", "RepDepth", "Size", "SizeBytes", "ColShare", "Files", "Folders", "ModifiedCol" },
            table.Columns.Select(c => c.Header).ToArray());
        Assert.Equal(ColumnVisibility.ExcelOnly, table.Columns[3].Visibility);
    }

    [Fact]
    public void FoldersTable_RespectsTheDepthLimit()
    {
        var root = SampleTree();
        var options = new ReportOptions { Scope = root, Source = "R", FolderDepth = 0 };

        var table = ReportBuilder.Build(options, Translate).Tables.Single(t => t.Name == "Folders");

        Assert.Single(table.Rows);
    }

    [Fact]
    public void FileTables_AreSortedAndKnowTheirTotals()
    {
        var data = Report(options: Options(SampleTree()) is var o ? new ReportOptions
        {
            Scope = o.Scope,
            Source = o.Source,
            OlderThanUtc = o.OlderThanUtc,
            TopCount = 2,
            Owners = o.Owners,
            Culture = o.Culture,
        } : null);

        var largest = data.Tables.Single(t => t.Name == "TabLargest");
        Assert.Equal(new object?[] { "e.zip", "a.jpg" }, largest.Rows.Select(r => r[0]).ToArray());
        Assert.Equal(1000L, largest.Rows[0][2]);
        Assert.Equal("alice", largest.Rows[0][4]);
        Assert.Equal(5, largest.TotalRows); // 5 files matched, only 2 are listed

        var old = data.Tables.Single(t => t.Name == "TabOld");
        Assert.Equal(new object?[] { "e.zip", "d.txt" }, old.Rows.Select(r => r[0]).ToArray());
        Assert.Equal(string.Empty, old.Rows[1][4]); // d.txt has no known owner
    }

    [Fact]
    public void TypeAgeAndOwnerTables_HaveSharesThatAddUpTo100()
    {
        var data = Report();

        foreach (var name in new[] { "TabTypes", "TabAge", "TabOwners" })
        {
            var table = data.Tables.Single(t => t.Name == name);
            var share = table.Columns.ToList().FindIndex(c => c.Kind == ColumnKind.Percent);
            Assert.Equal(100.0, table.Rows.Sum(r => (double)r[share]!), 6);
        }

        var owners = data.Tables.Single(t => t.Name == "TabOwners");
        Assert.Equal("alice", owners.Rows[0][0]); // 1500 bytes
        Assert.Equal("OwnerUnknown", owners.Rows[2][0]);
    }

    [Fact]
    public void TableRowsAreCutAtTheLimit()
    {
        var root = SampleTree();
        var options = new ReportOptions { Scope = root, Source = "R", TopCount = 100, MaxRowsPerTable = 2 };

        var table = ReportBuilder.Build(options, Translate).Tables.Single(t => t.Name == "TabLargest");

        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(5, table.TotalRows);
    }

    [Fact]
    public async Task Builder_ListsDuplicatesWithTheirPlannedAction()
    {
        var data = new byte[4096];
        new Random(3).NextBytes(data);
        var folder = Path.Combine(_dir, "dup");
        Directory.CreateDirectory(folder);
        System.IO.File.WriteAllBytes(Path.Combine(folder, "a.bin"), data);
        System.IO.File.SetLastWriteTimeUtc(Path.Combine(folder, "a.bin"), Now.AddYears(-3));
        System.IO.File.WriteAllBytes(Path.Combine(folder, "b.bin"), data);
        var scan = await new DiskScanner().ScanAsync(folder);
        var found = await DuplicateFinder.FindAsync(Analyzer.Files(scan.Root), new DuplicateFinderOptions { MinSize = 1 });
        var plan = CleanupPlanner.Plan(found.Groups, new CleanupOptions { ProtectedFolders = Array.Empty<string>() });

        var report = ReportBuilder.Build(
            new ReportOptions { Scope = scan.Root, Source = folder, DuplicateGroups = found.Groups, DuplicatePlan = plan },
            Translate);

        var table = report.Tables.Single(t => t.Name == "TabDuplicates");
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("DupKeep", table.Rows[0][1]);
        Assert.Equal("a.bin", table.Rows[0][2]);
        Assert.Equal("DupDelete", table.Rows[1][1]);
    }

    [Fact]
    public void Excel_ContainsASummaryAndOneSheetPerTable()
    {
        var path = Path.Combine(_dir, "report.xlsx");

        ExcelExporter.Export(path, Report());

        using var workbook = new XLWorkbook(path);
        Assert.Equal(
            new[] { "RepSummary", "Folders", "TabLargest", "TabOld", "TabTypes", "TabAge", "TabOwners" },
            workbook.Worksheets.Select(w => w.Name).ToArray());

        var summary = workbook.Worksheet("RepSummary");
        Assert.Equal("RepTitle", summary.Cell(1, 1).GetString());
        Assert.Equal(1, summary.Pictures.Count);
        Assert.Contains(summary.CellsUsed(), c => c.GetString() == "RepErrors");
    }

    [Fact]
    public void Excel_StoresRealNumbersPercentagesAndDates()
    {
        var path = Path.Combine(_dir, "typed.xlsx");

        ExcelExporter.Export(path, Report());

        using var workbook = new XLWorkbook(path);
        var largest = workbook.Worksheet("TabLargest");
        Assert.Equal("ColName", largest.Cell(1, 1).GetString());
        Assert.True(largest.Cell(1, 1).Style.Font.Bold);
        Assert.Equal("e.zip", largest.Cell(2, 1).GetString());
        Assert.Equal(1000, largest.Cell(2, 3).GetDouble()); // exact bytes, numeric (sortable)
        Assert.Equal("#,##0", largest.Cell(2, 3).Style.NumberFormat.Format);
        Assert.True(largest.Cell(2, 4).Value.IsDateTime);
        Assert.True(largest.SheetView.SplitRow >= 1, "The header row is not frozen");
        Assert.True(largest.AutoFilter.IsEnabled);

        var types = workbook.Worksheet("TabTypes");
        Assert.Equal("0.0%", types.Cell(2, 6).Style.NumberFormat.Format);
        Assert.InRange(types.Cell(2, 6).GetDouble(), 0.0, 1.0); // stored as a fraction, shown as a percentage
    }

    [Fact]
    public void Excel_SheetNamesAreValidAndUnique()
    {
        var table = new ReportTable
        {
            Name = "A/B:C*?[x]",
            Columns = new[] { new ReportColumn("h") },
            Rows = new[] { new object?[] { "v" } },
        };
        var data = new ReportData
        {
            Title = "t",
            Subtitle = "s",
            KeyFigures = Array.Empty<KeyValuePair<string, string>>(),
            Tables = new[] { table, table, new ReportTable { Name = new string('x', 50), Columns = table.Columns, Rows = table.Rows } },
            Strings = new ReportStrings("Summary", "Treemap", "Page", "of", "{0}/{1}", "by"),
            Culture = System.Globalization.CultureInfo.InvariantCulture,
        };
        var path = Path.Combine(_dir, "names.xlsx");

        ExcelExporter.Export(path, data);

        using var workbook = new XLWorkbook(path);
        var names = workbook.Worksheets.Select(w => w.Name).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, n =>
        {
            Assert.InRange(n.Length, 1, 31);
            Assert.DoesNotContain(n, c => "[]:*?/\\".Contains(c));
        });
    }

    [Fact]
    public void Pdf_IsAValidDocumentWithTitleTablesAndTreemap()
    {
        var path = Path.Combine(_dir, "report.pdf");

        PdfExporter.Export(path, Report());

        var bytes = System.IO.File.ReadAllBytes(path);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
        using var pdf = PdfDocument.Open(path);
        Assert.True(pdf.NumberOfPages >= 1);
        var text = string.Join(" ", pdf.GetPages().Select(p => p.Text));
        Assert.Contains("RepTitle", text);
        Assert.Contains("TabLargest", text);
        Assert.Contains("e.zip", text);
        Assert.Contains("alice", text);
        Assert.DoesNotContain("SizeBytes", text); // Excel-only columns are left out of the PDF
        Assert.True(pdf.GetPages().Sum(p => p.GetImages().Count()) >= 1, "The treemap picture is missing");
    }

    [Fact]
    public void Pdf_ShowsOnlyTheFirstRowsOfLongTablesAndSaysSo()
    {
        var rows = Enumerable.Range(1, 300).Select(i => new object?[] { "file" + i, (long)i }).ToList();
        var data = new ReportData
        {
            Title = "Big",
            Subtitle = "s",
            KeyFigures = Array.Empty<KeyValuePair<string, string>>(),
            Tables = new[]
            {
                new ReportTable
                {
                    Name = "Rows",
                    Columns = new[] { new ReportColumn("Name"), new ReportColumn("Value", ColumnKind.Integer) },
                    Rows = rows,
                },
            },
            Strings = new ReportStrings("Summary", "Treemap", "Page", "of", "{0} of {1} rows", "by"),
            Culture = System.Globalization.CultureInfo.InvariantCulture,
        };
        var path = Path.Combine(_dir, "big.pdf");

        PdfExporter.Export(path, data, new PdfOptions { MaxRowsPerTable = 25 });

        // The font joins "fi" and "fl" into one ligature character; undo that before searching.
        using var pdf = PdfDocument.Open(path);
        var text = string.Join(" ", pdf.GetPages().Select(p => p.Text)).Replace("\uFB01", "fi").Replace("\uFB02", "fl");
        Assert.Contains("25 of 300 rows", text);
        Assert.Contains("file25", text);
        Assert.DoesNotContain("file26", text);
    }
}
