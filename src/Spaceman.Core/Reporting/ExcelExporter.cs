using ClosedXML.Excel;

namespace Spaceman.Core.Reporting;

/// <summary>Writes a report as an Excel workbook: a summary sheet and one sheet per table (sortable, filterable).</summary>
public static class ExcelExporter
{
    private const int MaxDataRows = 1_048_575; // Excel allows 1,048,576 rows including the header
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#DCE6F2");

    public static void Export(string filePath, ReportData data)
    {
        using var workbook = Build(data);
        workbook.SaveAs(filePath);
    }

    public static XLWorkbook Build(ReportData data)
    {
        var workbook = new XLWorkbook();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        BuildSummary(workbook, data, usedNames);
        foreach (var table in data.Tables)
        {
            BuildTable(workbook, table, usedNames);
        }

        return workbook;
    }

    private static void BuildSummary(XLWorkbook workbook, ReportData data, HashSet<string> usedNames)
    {
        var sheet = workbook.Worksheets.Add(UniqueSheetName(data.Strings.Summary, usedNames));
        sheet.Cell(1, 1).Value = Clean(data.Title);
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 16;
        sheet.Cell(2, 1).Value = Clean(data.Subtitle);
        sheet.Cell(2, 1).Style.Font.FontColor = XLColor.Gray;
        sheet.Cell(3, 1).Value = Clean(data.Strings.GeneratedBy);
        sheet.Cell(3, 1).Style.Font.FontColor = XLColor.Gray;
        sheet.Cell(3, 1).Style.Font.Italic = true;

        var row = 5;
        foreach (var pair in data.KeyFigures)
        {
            sheet.Cell(row, 1).Value = Clean(pair.Key);
            sheet.Cell(row, 1).Style.Font.Bold = true;
            sheet.Cell(row, 2).Value = Clean(pair.Value);
            sheet.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            row++;
        }

        sheet.Column(1).Width = 28;
        sheet.Column(2).Width = 80;

        if (data.TreemapPng is { Length: > 0 } png)
        {
            sheet.Cell(row + 1, 1).Value = Clean(data.Strings.Treemap);
            sheet.Cell(row + 1, 1).Style.Font.Bold = true;

            // The stream must stay available until the workbook is saved, so it is not disposed here.
            var stream = new MemoryStream(png);
            var picture = sheet.AddPicture(stream).MoveTo(sheet.Cell(row + 2, 1));
            var width = PngWidth(png);
            if (width > 900)
            {
                picture.Scale(900.0 / width);
            }
        }
    }

    private static void BuildTable(XLWorkbook workbook, ReportTable table, HashSet<string> usedNames)
    {
        var sheet = workbook.Worksheets.Add(UniqueSheetName(table.Name, usedNames));
        var columns = table.Columns;
        var rowCount = Math.Min(table.Rows.Count, MaxDataRows);

        for (var c = 0; c < columns.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = Clean(columns[c].Header);
        }

        var header = sheet.Range(1, 1, 1, columns.Count);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = HeaderFill;
        header.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        sheet.SheetView.FreezeRows(1);

        for (var r = 0; r < rowCount; r++)
        {
            var values = table.Rows[r];
            for (var c = 0; c < columns.Count && c < values.Length; c++)
            {
                SetValue(sheet.Cell(r + 2, c + 1), columns[c].Kind, values[c]);
            }
        }

        for (var c = 0; c < columns.Count; c++)
        {
            var column = sheet.Column(c + 1);
            column.Width = EstimateWidth(columns[c], table.Rows, c);
            if (rowCount == 0)
            {
                continue;
            }

            var cells = sheet.Range(2, c + 1, rowCount + 1, c + 1);
            switch (columns[c].Kind)
            {
                case ColumnKind.Bytes:
                case ColumnKind.Integer:
                    cells.Style.NumberFormat.Format = "#,##0";
                    break;
                case ColumnKind.Percent:
                    cells.Style.NumberFormat.Format = "0.0%";
                    cells.AddConditionalFormat().DataBar(XLColor.FromHtml("#8FB4E8"));
                    break;
                case ColumnKind.DateTime:
                    cells.Style.NumberFormat.Format = "yyyy-mm-dd hh:mm";
                    cells.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                    break;
            }
        }

        if (rowCount > 0)
        {
            sheet.Range(1, 1, rowCount + 1, columns.Count).SetAutoFilter();
        }
    }

    private static void SetValue(IXLCell cell, ColumnKind kind, object? value)
    {
        switch (value)
        {
            case null:
                return;
            case string text:
                cell.Value = Clean(text);
                return;
            case long number:
                cell.Value = number;
                return;
            case int number:
                cell.Value = number;
                return;
            case double number:
                cell.Value = kind == ColumnKind.Percent ? number / 100.0 : number; // Excel stores percentages as fractions
                return;
            case DateTime date:
                var local = date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date;
                if (local.Year >= 1900)
                {
                    cell.Value = local;
                }

                return;
        }
    }

    /// <summary>Removes characters Excel cannot store and cuts overlong text (limit: 32,767 characters per cell).</summary>
    private static string Clean(string text)
    {
        var cleaned = new string(text.Where(ch => ch >= ' ' || ch is '\t' or '\n' or '\r').ToArray());
        return cleaned.Length > 32000 ? cleaned[..32000] : cleaned;
    }

    /// <summary>Estimated column width from the header and the first rows (no font measuring, so it works everywhere).</summary>
    private static double EstimateWidth(ReportColumn column, IReadOnlyList<object?[]> rows, int index)
    {
        var longest = column.Header.Length;
        foreach (var row in rows.Take(200))
        {
            var length = row[index] switch
            {
                string text => text.Length,
                long => 14,
                int => 8,
                double => 8,
                DateTime => 17,
                _ => 0,
            };
            longest = Math.Max(longest, length);
        }

        return Math.Clamp(longest * 1.15 + 2, 8, 80);
    }

    private static string UniqueSheetName(string name, HashSet<string> used)
    {
        var clean = new string(name.Select(ch => "[]:*?/\\".Contains(ch) ? '_' : ch).ToArray()).Trim('\'', ' ');
        if (clean.Length == 0)
        {
            clean = "Sheet";
        }

        if (clean.Length > 31)
        {
            clean = clean[..31];
        }

        var candidate = clean;
        var number = 2;
        while (!used.Add(candidate))
        {
            var suffix = $" ({number++})";
            candidate = clean[..Math.Min(clean.Length, 31 - suffix.Length)] + suffix;
        }

        return candidate;
    }

    private static int PngWidth(byte[] png)
    {
        // PNG: 8-byte signature, then the IHDR chunk with the width as a big-endian number at offset 16.
        return png.Length > 24 && png[0] == 0x89 && png[1] == 0x50
            ? (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]
            : 0;
    }
}
