using System.Globalization;
using Spaceman.Core.Export;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;
using Spaceman.Core.Storage;
using Spaceman.Core.Util;

namespace Spaceman.Core.Tests;

public sealed class ExportAndStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("spaceman-test-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private async Task<ScanResult> ScanSample()
    {
        var data = Path.Combine(_dir, "data");
        Directory.CreateDirectory(Path.Combine(data, "docs;special"));
        File.WriteAllBytes(Path.Combine(data, "docs;special", "a.txt"), new byte[100]);
        File.WriteAllBytes(Path.Combine(data, "b.bin"), new byte[2000]);
        return await new DiskScanner().ScanAsync(data);
    }

    [Fact]
    public async Task Csv_WritesHeaderFoldersAndOptionallyFiles()
    {
        var result = await ScanSample();
        var options = new CsvExportOptions { Delimiter = ';', Culture = CultureInfo.InvariantCulture };

        var foldersOnly = new StringWriter();
        CsvExporter.Write(result.Root, foldersOnly, options);
        var lines = foldersOnly.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length); // header + root + one subfolder
        Assert.StartsWith("Path;Type;", lines[0]);
        Assert.Contains("2100", lines[1]);

        var withFiles = new StringWriter();
        CsvExporter.Write(result.Root, withFiles, new CsvExportOptions
        {
            Delimiter = ';',
            Culture = CultureInfo.InvariantCulture,
            IncludeFiles = true,
        });
        Assert.Equal(5, withFiles.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task Csv_QuotesFieldsContainingTheDelimiter()
    {
        var result = await ScanSample();
        var writer = new StringWriter();

        CsvExporter.Write(result.Root, writer, new CsvExportOptions { Delimiter = ';', Culture = CultureInfo.InvariantCulture });

        var line = writer.ToString()
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
            .Single(l => l.Contains("docs;special"));
        Assert.StartsWith("\"", line);
        Assert.Contains("docs;special\";", line);
    }

    [Fact]
    public async Task Csv_FileStartsWithUtf8Bom()
    {
        var result = await ScanSample();
        var file = Path.Combine(_dir, "out.csv");

        CsvExporter.Export(result.Root, file, new CsvExportOptions { Culture = CultureInfo.InvariantCulture });

        var bytes = File.ReadAllBytes(file);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
    }

    [Fact]
    public async Task Store_RoundTripKeepsTreeSizesAndOrder()
    {
        var result = await ScanSample();
        var file = Path.Combine(_dir, "scan.spaceman");

        ScanStore.Save(file, result);
        var loaded = ScanStore.Load(file);

        Assert.Equal(result.Source, loaded.Source);
        Assert.Equal(result.Root.Size, loaded.Root.Size);
        Assert.Equal(result.Root.FileCount, loaded.Root.FileCount);
        Assert.Equal(Flatten(result.Root), Flatten(loaded.Root));
    }

    private static List<string> Flatten(Node root)
    {
        var list = new List<string>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            list.Add($"{node.Name}|{node.IsDirectory}|{node.Size}");
            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(node.Children[i]);
            }
        }

        return list;
    }
}

public sealed class UtilTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1,023 B")]
    [InlineData(1024, "1.00 KB")]
    [InlineData(1536, "1.50 KB")]
    [InlineData(10L * 1024 * 1024, "10.0 MB")]
    [InlineData(500L * 1024 * 1024 * 1024, "500 GB")]
    public void SizeFormatter_FormatsLikeWindows(long bytes, string expected)
    {
        Assert.Equal(expected, SizeFormatter.Format(bytes, new CultureInfo("en-US")));
    }

    [Theory]
    [InlineData(".JPG", FileCategory.Images)]
    [InlineData("mkv", FileCategory.Video)]
    [InlineData(".zip", FileCategory.Archives)]
    [InlineData(".unknownext", FileCategory.Other)]
    [InlineData("", FileCategory.Other)]
    public void FileCategories_MapsExtensions(string extension, FileCategory expected)
    {
        Assert.Equal(expected, FileCategories.Of(extension));
    }
}
