using System.Text;

namespace Spaceman.Core.Export;

/// <summary>Writes arbitrary tables (headers + rows of text) as CSV. Used for the analysis lists.</summary>
public static class CsvTable
{
    /// <summary>Writes a UTF-8 file with BOM, so Excel opens umlauts correctly.</summary>
    public static void Export(string filePath, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, char delimiter)
    {
        using var writer = new StreamWriter(filePath, false, new UTF8Encoding(true));
        Write(writer, headers, rows, delimiter);
    }

    public static void Write(TextWriter writer, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, char delimiter)
    {
        WriteRow(writer, headers, delimiter);
        foreach (var row in rows)
        {
            WriteRow(writer, row, delimiter);
        }
    }

    private static void WriteRow(TextWriter writer, IReadOnlyList<string> fields, char delimiter)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0)
            {
                writer.Write(delimiter);
            }

            writer.Write(CsvExporter.Escape(fields[i], delimiter));
        }

        writer.Write("\r\n");
    }
}
