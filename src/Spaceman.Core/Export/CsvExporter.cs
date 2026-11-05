using System.Globalization;
using System.Text;
using Spaceman.Core.Model;

namespace Spaceman.Core.Export;

public sealed class CsvExportOptions
{
    /// <summary>Include files, not only folders. Can produce very large files.</summary>
    public bool IncludeFiles { get; init; }

    /// <summary>Maximum depth below the export root (0 = only the root itself).</summary>
    public int MaxDepth { get; init; } = int.MaxValue;

    public CultureInfo Culture { get; init; } = CultureInfo.CurrentCulture;

    /// <summary>Column separator. Default: the culture's list separator (";" for German, "," for English).</summary>
    public char? Delimiter { get; init; }

    /// <summary>Seven headers: path, type, size in bytes, size, files, folders, modified.</summary>
    public IReadOnlyList<string> Headers { get; init; } =
        new[] { "Path", "Type", "Size (bytes)", "Size", "Files", "Folders", "Modified" };

    public string FolderLabel { get; init; } = "Folder";
    public string FileLabel { get; init; } = "File";
}

public static class CsvExporter
{
    /// <summary>Writes a CSV file as UTF-8 with BOM, so Excel opens umlauts correctly.</summary>
    public static void Export(Node root, string filePath, CsvExportOptions options)
    {
        using var writer = new StreamWriter(filePath, false, new UTF8Encoding(true));
        Write(root, writer, options);
    }

    public static void Write(Node root, TextWriter writer, CsvExportOptions options)
    {
        var delimiter = options.Delimiter ?? ListSeparator(options.Culture);
        var separator = delimiter.ToString();

        writer.Write(string.Join(separator, options.Headers.Select(h => Escape(h, delimiter))));
        writer.Write("\r\n");

        var stack = new Stack<(Node Node, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();

            var fields = new[]
            {
                Escape(node.FullPath, delimiter),
                Escape(node.IsDirectory ? options.FolderLabel : options.FileLabel, delimiter),
                node.Size.ToString(CultureInfo.InvariantCulture),
                Escape(Util.SizeFormatter.Format(node.Size, options.Culture), delimiter),
                node.FileCount.ToString(CultureInfo.InvariantCulture),
                node.DirectoryCount.ToString(CultureInfo.InvariantCulture),
                node.Modified == default
                    ? string.Empty
                    : node.Modified.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            };
            writer.Write(string.Join(separator, fields));
            writer.Write("\r\n");

            if (!node.IsDirectory || depth >= options.MaxDepth)
            {
                continue;
            }

            // Push in reverse so the largest child is written first.
            var children = node.Children;
            for (var i = children.Count - 1; i >= 0; i--)
            {
                var child = children[i];
                if (child.IsDirectory || options.IncludeFiles)
                {
                    stack.Push((child, depth + 1));
                }
            }
        }
    }

    /// <summary>Column separator for a culture: ";" for German, "," for English.</summary>
    public static char ListSeparator(CultureInfo culture)
    {
        var separator = culture.TextInfo.ListSeparator.Trim();
        return separator.Length == 1 ? separator[0] : ';';
    }

    internal static string Escape(string value, char delimiter)
    {
        if (value.IndexOfAny(new[] { delimiter, '"', '\r', '\n' }) < 0)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
