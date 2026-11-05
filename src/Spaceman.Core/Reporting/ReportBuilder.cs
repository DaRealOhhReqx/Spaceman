using System.Globalization;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;
using Spaceman.Core.Util;

namespace Spaceman.Core.Reporting;

public sealed class ReportOptions
{
    /// <summary>The folder (or whole scan) the report is about.</summary>
    public required Node Scope { get; init; }

    /// <summary>The path that was scanned.</summary>
    public required string Source { get; init; }

    public DateTime ScannedAtUtc { get; init; }

    public TimeSpan ScanDuration { get; init; }

    /// <summary>Number of folders that could not be read.</summary>
    public int ErrorCount { get; init; }

    public FileFilter Filter { get; init; } = FileFilter.None;

    /// <summary>Readable description of the filter, shown in the summary; null = none.</summary>
    public string? FilterDescription { get; init; }

    public AgeBasis AgeBasis { get; init; }

    /// <summary>Files older than this are listed as "old files".</summary>
    public DateTime OlderThanUtc { get; init; } = DateTime.UtcNow.AddYears(-1);

    /// <summary>Length of the lists of largest and old files.</summary>
    public int TopCount { get; init; } = 1000;

    /// <summary>How many folder levels the folder table shows (0 = only the scope itself).</summary>
    public int FolderDepth { get; init; } = 3;

    public int MaxRowsPerTable { get; init; } = 100_000;

    public IReadOnlyList<OwnerInfo> Owners { get; init; } = Array.Empty<OwnerInfo>();

    public IReadOnlyList<DuplicateGroup> DuplicateGroups { get; init; } = Array.Empty<DuplicateGroup>();

    public CleanupPlan? DuplicatePlan { get; init; }

    public byte[]? TreemapPng { get; init; }

    public CultureInfo Culture { get; init; } = CultureInfo.CurrentCulture;
}

/// <summary>
/// Turns a scan into the tables of a report. Texts come from a translator (key to text), so the
/// builder does not depend on any UI language handling.
/// </summary>
public static class ReportBuilder
{
    public static ReportData Build(ReportOptions o, Func<string, string> t)
    {
        var c = o.Culture;
        var scope = o.Scope;

        var figures = new List<KeyValuePair<string, string>> { new(t("RepSource"), o.Source) };
        if (!string.Equals(scope.FullPath, o.Source, StringComparison.OrdinalIgnoreCase))
        {
            figures.Add(new(t("RepScope"), scope.FullPath));
        }

        figures.Add(new(t("RepScanned"), o.ScannedAtUtc.ToLocalTime().ToString("g", c)));
        figures.Add(new(t("RepDuration"), o.ScanDuration.TotalSeconds.ToString("0.0", c) + " s"));
        figures.Add(new(t("RepTotalSize"), $"{SizeFormatter.Format(scope.Size, c)} ({scope.Size.ToString("N0", c)} B)"));
        figures.Add(new(t("Files"), scope.FileCount.ToString("N0", c)));
        figures.Add(new(t("Folders"), scope.DirectoryCount.ToString("N0", c)));
        figures.Add(new(t("RepErrors"), o.ErrorCount.ToString("N0", c)));
        if (!string.IsNullOrWhiteSpace(o.FilterDescription))
        {
            figures.Add(new(t("RepFilter"), o.FilterDescription));
        }

        var tables = new List<ReportTable>
        {
            FoldersTable(o, t),
            FileTable(t("TabLargest"), Analyzer.LargestFiles(scope, o.Filter, o.TopCount), o, t),
            FileTable(t("TabOld"), Analyzer.OldFiles(scope, o.Filter, o.AgeBasis, o.OlderThanUtc, o.TopCount), o, t),
            TypesTable(o, t),
            AgeTable(o, t),
        };

        if (o.Owners.Count > 0)
        {
            tables.Add(OwnersTable(o, t));
        }

        if (o.DuplicateGroups.Count > 0 && o.DuplicatePlan is not null)
        {
            tables.Add(DuplicatesTable(o, t));
        }

        return new ReportData
        {
            Title = t("RepTitle"),
            Subtitle = o.Source,
            KeyFigures = figures,
            Tables = tables,
            TreemapPng = o.TreemapPng,
            Culture = c,
            Strings = new ReportStrings(
                t("RepSummary"), t("RepTreemap"), t("RepPage"), t("RepOf"), t("RepTruncated"), t("RepGeneratedBy")),
        };
    }

    private static ReportColumn[] SizeColumns(Func<string, string> t) => new[]
    {
        new ReportColumn(t("Size")),
        new ReportColumn(t("SizeBytes"), ColumnKind.Bytes, ColumnVisibility.ExcelOnly),
    };

    private static ReportTable Make(string name, ReportColumn[] columns, List<object?[]> rows, long total, int max)
    {
        var shown = rows.Count > max ? rows.GetRange(0, max) : rows;
        return new ReportTable
        {
            Name = name,
            Columns = columns,
            Rows = shown,
            TotalRows = total > shown.Count ? total : 0,
        };
    }

    private static DateTime? KnownDate(DateTime date) => Analyzer.IsUnknownDate(date) ? null : date;

    private static ReportTable FoldersTable(ReportOptions o, Func<string, string> t)
    {
        var c = o.Culture;
        var total = Math.Max(1, o.Scope.Size);
        var rows = new List<object?[]>();
        long count = 0;

        // Pre-order: a folder is followed by its subfolders; the children are already sorted by size.
        var stack = new Stack<(Node Node, int Depth)>();
        stack.Push((o.Scope, 0));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();
            if (!node.IsDirectory)
            {
                continue;
            }

            count++;
            if (rows.Count < o.MaxRowsPerTable)
            {
                rows.Add(new object?[]
                {
                    node.FullPath, (long)depth, SizeFormatter.Format(node.Size, c), node.Size,
                    100.0 * node.Size / total, node.FileCount, node.DirectoryCount, KnownDate(node.Modified),
                });
            }

            if (depth < o.FolderDepth)
            {
                for (var i = node.Children.Count - 1; i >= 0; i--)
                {
                    if (node.Children[i].IsDirectory)
                    {
                        stack.Push((node.Children[i], depth + 1));
                    }
                }
            }
        }

        var columns = new List<ReportColumn> { new(t("Path")), new(t("RepDepth"), ColumnKind.Integer) };
        columns.AddRange(SizeColumns(t));
        columns.Add(new ReportColumn(t("ColShare"), ColumnKind.Percent));
        columns.Add(new ReportColumn(t("Files"), ColumnKind.Integer));
        columns.Add(new ReportColumn(t("Folders"), ColumnKind.Integer));
        columns.Add(new ReportColumn(t("ModifiedCol"), ColumnKind.DateTime));
        return Make(t("Folders"), columns.ToArray(), rows, count, o.MaxRowsPerTable);
    }

    private static ReportTable FileTable(string name, FileListResult result, ReportOptions o, Func<string, string> t)
    {
        var c = o.Culture;
        var rows = result.Items
            .Select(f => new object?[]
            {
                f.Name,
                SizeFormatter.Format(f.Size, c),
                f.Size,
                KnownDate(Analyzer.DateOf(f, o.AgeBasis)),
                OwnerName(f.OwnerId, o.Owners, string.Empty),
                f.Parent?.FullPath ?? string.Empty,
            })
            .ToList();

        var columns = new List<ReportColumn> { new(t("ColName")) };
        columns.AddRange(SizeColumns(t));
        columns.Add(new ReportColumn(t("DateBasis"), ColumnKind.DateTime));
        columns.Add(new ReportColumn(t("ColOwner")));
        columns.Add(new ReportColumn(t("Path")));
        return Make(name, columns.ToArray(), rows, result.TotalCount, o.MaxRowsPerTable);
    }

    private static ReportTable TypesTable(ReportOptions o, Func<string, string> t)
    {
        var c = o.Culture;
        var stats = Analyzer.FileTypes(o.Scope, o.Filter);
        var total = Math.Max(1, stats.Sum(s => s.Size));
        var rows = stats
            .Select(s => new object?[]
            {
                s.Extension.Length == 0 ? t("NoExtension") : s.Extension,
                t("Cat" + s.Category),
                s.Count,
                SizeFormatter.Format(s.Size, c),
                s.Size,
                100.0 * s.Size / total,
            })
            .ToList();

        var columns = new List<ReportColumn> { new(t("ColExt")), new(t("ColCategory")), new(t("ColCount"), ColumnKind.Integer) };
        columns.AddRange(SizeColumns(t));
        columns.Add(new ReportColumn(t("ColShare"), ColumnKind.Percent));
        return Make(t("TabTypes"), columns.ToArray(), rows, rows.Count, o.MaxRowsPerTable);
    }

    private static ReportTable AgeTable(ReportOptions o, Func<string, string> t)
    {
        var c = o.Culture;
        var stats = Analyzer.AgeDistribution(o.Scope, o.Filter, o.AgeBasis, DateTime.UtcNow);
        var total = Math.Max(1, stats.Sum(s => s.Size));
        var rows = stats
            .Select(s => new object?[]
            {
                t("Age" + s.Bucket), s.Count, SizeFormatter.Format(s.Size, c), s.Size, 100.0 * s.Size / total,
            })
            .ToList();

        var columns = new List<ReportColumn> { new(t("ColAgeClass")), new(t("ColCount"), ColumnKind.Integer) };
        columns.AddRange(SizeColumns(t));
        columns.Add(new ReportColumn(t("ColShare"), ColumnKind.Percent));
        return Make(t("TabAge"), columns.ToArray(), rows, rows.Count, o.MaxRowsPerTable);
    }

    private static ReportTable OwnersTable(ReportOptions o, Func<string, string> t)
    {
        var c = o.Culture;
        var stats = Analyzer.OwnerStats(o.Scope, o.Filter);
        var total = Math.Max(1, stats.Sum(s => s.Size));
        var rows = stats
            .Select(s => new object?[]
            {
                OwnerName(s.OwnerId, o.Owners, t("OwnerUnknown")), s.Count, SizeFormatter.Format(s.Size, c), s.Size, 100.0 * s.Size / total,
            })
            .ToList();

        var columns = new List<ReportColumn> { new(t("ColOwner")), new(t("ColCount"), ColumnKind.Integer) };
        columns.AddRange(SizeColumns(t));
        columns.Add(new ReportColumn(t("ColShare"), ColumnKind.Percent));
        return Make(t("TabOwners"), columns.ToArray(), rows, rows.Count, o.MaxRowsPerTable);
    }

    private static ReportTable DuplicatesTable(ReportOptions o, Func<string, string> t)
    {
        var c = o.Culture;
        var infos = DuplicateRows.Build(o.DuplicateGroups, o.DuplicatePlan!);
        var rows = infos
            .Select(i => new object?[]
            {
                (long)i.GroupNumber,
                t("Dup" + i.Action),
                i.Node.Name,
                SizeFormatter.Format(i.Node.Size, c),
                i.Node.Size,
                KnownDate(i.Node.Modified),
                i.Node.Parent?.FullPath ?? string.Empty,
            })
            .ToList();

        var columns = new List<ReportColumn>
        {
            new(t("DupColGroup"), ColumnKind.Integer), new(t("DupColAction")), new(t("ColName")),
        };
        columns.AddRange(SizeColumns(t));
        columns.Add(new ReportColumn(t("ModifiedCol"), ColumnKind.DateTime));
        columns.Add(new ReportColumn(t("Path")));
        return Make(t("TabDuplicates"), columns.ToArray(), rows, rows.Count, o.MaxRowsPerTable);
    }

    private static string OwnerName(int ownerId, IReadOnlyList<OwnerInfo> owners, string unknown) =>
        ownerId >= 0 && ownerId < owners.Count ? owners[ownerId].Name : unknown;
}
