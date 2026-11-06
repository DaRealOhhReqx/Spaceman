using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Spaceman.Core.Util;

namespace Spaceman.Core.Reporting;

public sealed class PdfOptions
{
    /// <summary>A PDF is for reading, not for filtering: each table shows only its first rows (the Excel file has all).</summary>
    public int MaxRowsPerTable { get; init; } = 60;
}

/// <summary>Writes a report as a PDF: summary, treemap picture and the first rows of every table.</summary>
public static class PdfExporter
{
    static PdfExporter()
    {
        // Free for individuals and small companies (see https://www.questpdf.com/license/).
        QuestPDF.Settings.License = LicenseType.Community;

        // File names can contain any character; a missing glyph must not abort the whole report.
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
    }

    public static void Export(string filePath, ReportData data, PdfOptions? options = null)
    {
        var maxRows = Math.Max(1, options?.MaxRowsPerTable ?? 60);
        var grey = Colors.Grey.Darken1;

        Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(9));

                page.Header().PaddingBottom(8).Text(data.Title).FontSize(8).FontColor(grey);
                page.Content().Column(column => Compose(column, data, maxRows));
                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text(data.Strings.GeneratedBy).FontSize(8).FontColor(grey);
                    row.RelativeItem().AlignRight().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor(grey));
                        text.Span(data.Strings.Page + " ");
                        text.CurrentPageNumber();
                        text.Span(" " + data.Strings.Of + " ");
                        text.TotalPages();
                    });
                });
            });
        }).GeneratePdf(filePath);
    }

    private static void Compose(ColumnDescriptor column, ReportData data, int maxRows)
    {
        column.Spacing(12);
        column.Item().Text(data.Title).FontSize(22).Bold();
        column.Item().Text(Shorten(data.Subtitle, 120)).FontColor(Colors.Grey.Darken1);

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(150);
                columns.RelativeColumn();
            });
            foreach (var pair in data.KeyFigures)
            {
                table.Cell().PaddingVertical(2).Text(Shorten(pair.Key, 60)).SemiBold();
                table.Cell().PaddingVertical(2).Text(Shorten(pair.Value, 120));
            }
        });

        if (data.TreemapPng is { Length: > 0 } png)
        {
            column.Item().Text(data.Strings.Treemap).FontSize(13).SemiBold();
            column.Item().Image(png).FitWidth();
        }

        foreach (var table in data.Tables)
        {
            column.Item().Element(container => ComposeTable(container, table, data, maxRows));
        }
    }

    private static void ComposeTable(IContainer container, ReportTable table, ReportData data, int maxRows)
    {
        var culture = data.Culture;
        var visible = Enumerable.Range(0, table.Columns.Count)
            .Where(i => table.Columns[i].Visibility != ColumnVisibility.ExcelOnly)
            .ToList();
        var shown = Math.Min(maxRows, table.Rows.Count);
        var total = Math.Max(table.TotalRows, table.Rows.Count);

        container.Column(column =>
        {
            column.Spacing(3);
            column.Item().Text(Shorten(table.Name, 80)).FontSize(13).SemiBold();
            if (shown < total)
            {
                var note = string.Format(culture, data.Strings.TruncatedFormat, shown.ToString("N0", culture), total.ToString("N0", culture));
                column.Item().Text(note).FontSize(8).FontColor(Colors.Grey.Darken1);
            }

            column.Item().Table(grid =>
            {
                grid.ColumnsDefinition(columns =>
                {
                    foreach (var index in visible)
                    {
                        if (table.Columns[index].Kind == ColumnKind.Text)
                        {
                            columns.RelativeColumn(3);
                        }
                        else
                        {
                            columns.RelativeColumn(1.3f);
                        }
                    }
                });

                grid.Header(header =>
                {
                    foreach (var index in visible)
                    {
                        Align(header.Cell().Background(Colors.Grey.Lighten3).Padding(3), table.Columns[index].Kind)
                            .Text(Shorten(table.Columns[index].Header, 30))
                            .SemiBold();
                    }
                });

                for (var r = 0; r < shown; r++)
                {
                    var row = table.Rows[r];
                    var background = r % 2 == 1 ? Colors.Grey.Lighten4 : Colors.White;
                    foreach (var index in visible)
                    {
                        var kind = table.Columns[index].Kind;
                        Align(grid.Cell().Background(background).Padding(3), kind)
                            .Text(Format(index < row.Length ? row[index] : null, kind, culture));
                    }
                }
            });
        });
    }

    private static IContainer Align(IContainer cell, ColumnKind kind) =>
        kind is ColumnKind.Bytes or ColumnKind.Integer or ColumnKind.Percent ? cell.AlignRight() : cell;

    private static string Format(object? value, ColumnKind kind, CultureInfo culture) => value switch
    {
        null => string.Empty,
        string text => Shorten(text, 70),
        long number when kind == ColumnKind.Bytes => SizeFormatter.Format(number, culture),
        long number => number.ToString("N0", culture),
        int number => number.ToString("N0", culture),
        double percent => percent.ToString("0.0", culture) + " %",
        DateTime date => (date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date).ToString("g", culture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Cuts long text but keeps its end, because for paths the file name matters most.</summary>
    private static string Shorten(string text, int max) =>
        text.Length <= max ? text : "…" + text[^(max - 1)..];
}
