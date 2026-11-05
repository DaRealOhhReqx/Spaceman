using System.Globalization;

namespace Spaceman.Core.Reporting;

public enum ColumnKind
{
    Text,

    /// <summary>A size in bytes (long). Excel shows the number, PDF a readable size such as "1.5 MB".</summary>
    Bytes,

    /// <summary>A whole number (long).</summary>
    Integer,

    /// <summary>A percentage from 0 to 100 (double).</summary>
    Percent,

    /// <summary>A point in time (DateTime, UTC or local; null = unknown).</summary>
    DateTime,
}

public enum ColumnVisibility
{
    Both,

    /// <summary>Only in the Excel file (e.g. exact byte counts next to a readable size).</summary>
    ExcelOnly,
}

public sealed record ReportColumn(string Header, ColumnKind Kind = ColumnKind.Text, ColumnVisibility Visibility = ColumnVisibility.Both);

/// <summary>A table of the report: one sheet in Excel, one section in the PDF.</summary>
public sealed class ReportTable
{
    public required string Name { get; init; }

    public required IReadOnlyList<ReportColumn> Columns { get; init; }

    /// <summary>Rows with one value per column, typed according to <see cref="ReportColumn.Kind"/>.</summary>
    public required IReadOnlyList<object?[]> Rows { get; init; }

    /// <summary>Number of rows before the table was cut off; 0 = nothing was cut off.</summary>
    public long TotalRows { get; init; }
}

/// <summary>Fixed texts of the exporters, already translated.</summary>
/// <param name="TruncatedFormat">Format with {0} = rows shown, {1} = rows in total.</param>
public sealed record ReportStrings(
    string Summary,
    string Treemap,
    string Page,
    string Of,
    string TruncatedFormat,
    string GeneratedBy);

/// <summary>Everything an exporter needs, independent of Excel or PDF.</summary>
public sealed class ReportData
{
    public required string Title { get; init; }

    public required string Subtitle { get; init; }

    /// <summary>Label/value pairs for the summary (already formatted).</summary>
    public required IReadOnlyList<KeyValuePair<string, string>> KeyFigures { get; init; }

    public required IReadOnlyList<ReportTable> Tables { get; init; }

    /// <summary>Picture of the treemap (PNG), or null.</summary>
    public byte[]? TreemapPng { get; init; }

    public required ReportStrings Strings { get; init; }

    public required CultureInfo Culture { get; init; }
}
