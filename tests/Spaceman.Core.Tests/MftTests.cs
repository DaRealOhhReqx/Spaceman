using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Spaceman.Core.Analysis;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;
using Spaceman.Core.Scanning.Mft;

namespace Spaceman.Core.Tests;

public sealed class NtfsFormatTests
{
    [Fact]
    public void RunList_DecodesLengthAndOffset()
    {
        // 0x21: 1 byte length, 2 bytes offset -> 0x18 clusters starting at cluster 0x5634
        var runs = NtfsFormat.ParseRunList(new byte[] { 0x21, 0x18, 0x34, 0x56, 0x00 });

        Assert.Equal(new[] { new MftRun(0x5634, 0x18) }, runs);
    }

    [Fact]
    public void RunList_OffsetsAreRelativeAndSigned()
    {
        // Run 1: 5 clusters at 0x10020. Run 2: 3 clusters, offset 0xFFF0 = -16 -> 0x10010.
        var runs = NtfsFormat.ParseRunList(new byte[] { 0x31, 0x05, 0x20, 0x00, 0x01, 0x21, 0x03, 0xF0, 0xFF, 0x00 });

        Assert.Equal(new[] { new MftRun(0x10020, 5), new MftRun(0x10010, 3) }, runs);
    }

    [Fact]
    public void RunList_RecognizesSparseRuns()
    {
        var runs = NtfsFormat.ParseRunList(new byte[] { 0x01, 0x08, 0x00 });

        Assert.Equal(new[] { new MftRun(-1, 8) }, runs);
    }

    private static byte[] RecordWithFixups(ushort check)
    {
        var record = new byte[1024];
        "FILE"u8.CopyTo(record);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), 0x30); // update sequence array offset
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(6), 3);    // check value + one entry per 512 bytes
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x30), check);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x32), 0x1111);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x34), 0x2222);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(510), check);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(1022), check);
        return record;
    }

    [Fact]
    public void Fixups_RestoreTheRealBytesAtTheEndOfEverySector()
    {
        var record = RecordWithFixups(0xABCD);

        var result = NtfsFormat.ApplyFixups(record);

        Assert.Equal(FixupResult.Ok, result);
        Assert.Equal(0x1111, BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(510)));
        Assert.Equal(0x2222, BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(1022)));
    }

    [Fact]
    public void Fixups_DetectATornRecord()
    {
        var record = RecordWithFixups(0xABCD);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(1022), 0x9999); // second sector was not written

        Assert.Equal(FixupResult.Damaged, NtfsFormat.ApplyFixups(record));
    }

    [Fact]
    public void Fixups_TellUnusedSpaceFromDamagedRecords()
    {
        Assert.Equal(FixupResult.NotARecord, NtfsFormat.ApplyFixups(new byte[1024]));

        var bad = new byte[1024];
        "BAAD"u8.CopyTo(bad);
        Assert.Equal(FixupResult.Damaged, NtfsFormat.ApplyFixups(bad));
    }
}

/// <summary>
/// Compares the fast scan with the normal scan on a real NTFS drive. They need administrator rights; the CI build
/// has them, so there a missing fast scan is a failure. Elsewhere these tests do nothing.
/// </summary>
public sealed class MftScannerTests : IDisposable
{
    private static readonly bool InCi = Environment.GetEnvironmentVariable("CI") == "true";
    // For files, "reparse point" and "sparse" differ between the table (always accurate) and the folder listing
    // (e.g. for files compressed by Windows), so only folders are compared by reparse point. Folders decide
    // whether a scan follows them, files are only counted.
    private const FileAttributes ComparedFileAttributes =
        FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Directory;
    private const FileAttributes ComparedFolderAttributes = ComparedFileAttributes | FileAttributes.ReparsePoint;

    private readonly string _dir = Directory.CreateTempSubdirectory("spaceman-mft-").FullName;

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

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newFileName, string existingFileName, IntPtr securityAttributes);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, ref ushort inBuffer, int inSize, IntPtr outBuffer, int outSize, out int returned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, IntPtr inBuffer, int inSize, IntPtr outBuffer, int outSize, out int returned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushFileBuffers(Microsoft.Win32.SafeHandles.SafeFileHandle handle);

    private static byte[] Bytes(int length)
    {
        var bytes = new byte[length];
        new Random(length).NextBytes(bytes);
        return bytes;
    }

    private void Put(string relative, byte[] content)
    {
        var path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    /// <summary>Folder with the cases that are easy to get wrong when reading the table directly.</summary>
    private void CreateTestFiles()
    {
        Put("tiny.txt", Bytes(10));                                 // stored inside the table record itself
        Put("small.bin", Bytes(5 * 1024));
        Put("big.bin", Bytes(3 * 1024 * 1024));
        Put("empty.dat", Array.Empty<byte>());
        Put("ÄÖÜ ß 日本語.txt", Bytes(100));
        Put("a very long file name with spaces and many words.document.txt", Bytes(50)); // gets an 8.3 alias too
        Put(Path.Combine("sub", "deeper", "deepest", "file.bin"), Bytes(20 * 1024));
        for (var i = 0; i < 200; i++)
        {
            Put(Path.Combine("many", $"file-{i:000}.txt"), Bytes(100 + i));
        }

        Put("ads.txt", Bytes(5));
        File.WriteAllText(Path.Combine(_dir, "ads.txt") + ":secret", new string('x', 5000)); // alternate data stream: not counted

        Put("flags-readonly.txt", Bytes(7));
        File.SetAttributes(Path.Combine(_dir, "flags-readonly.txt"), FileAttributes.ReadOnly);
        Put("flags-hidden-system.txt", Bytes(8));
        File.SetAttributes(Path.Combine(_dir, "flags-hidden-system.txt"), FileAttributes.Hidden | FileAttributes.System);

        Assert.True(CreateHardLink(Path.Combine(_dir, "link.bin"), Path.Combine(_dir, "big.bin"), IntPtr.Zero), "hard link");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_dir, "linkdir"), Path.Combine(_dir, "sub"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // needs a privilege; the other cases still run
        }

        // A compressed file and a sparse file: their size on disk is smaller than the file size, the file size counts.
        var compressed = Path.Combine(_dir, "compressed.txt");
        File.WriteAllText(compressed, new string('a', 200_000));
        using (var handle = File.OpenHandle(compressed, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ushort format = 1; // COMPRESSION_FORMAT_DEFAULT
            DeviceIoControl(handle, 0x9C040, ref format, sizeof(ushort), IntPtr.Zero, 0, out _, IntPtr.Zero);
        }

        var sparse = Path.Combine(_dir, "sparse.bin");
        File.WriteAllBytes(sparse, Bytes(1000));
        using (var handle = File.OpenHandle(sparse, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            DeviceIoControl(handle, 0x900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);
            RandomAccess.SetLength(handle, 10 * 1024 * 1024);
        }
    }

    /// <summary>The fast scan reads what is on the disk; newly created files may still be in the cache. Write them out.</summary>
    private static void FlushVolume(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path))!.TrimEnd('\\');
            using var volume = File.OpenHandle(@"\\.\" + root, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            FlushFileBuffers(volume);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Thread.Sleep(12_000); // the lazy writer gets to it in a few seconds
        }
    }

    private static ScanResult? FastScan(string path, CancellationToken ct = default)
    {
        var outcome = MftScanner.TryScan(path, null, ct);
        if (outcome.Result is not null)
        {
            return outcome.Result;
        }

        if (InCi)
        {
            Assert.Fail($"The fast scan was not possible: {outcome.Reason} {outcome.Detail}");
        }

        return null;
    }

    private static Dictionary<string, (bool IsDirectory, long Size, FileAttributes Attributes, NodeFlags Flags, DateTime Modified, FileAttributes Raw)> Flatten(Node root)
    {
        var map = new Dictionary<string, (bool, long, FileAttributes, NodeFlags, DateTime, FileAttributes)>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<(Node Node, string Path)>();
        stack.Push((root, string.Empty));
        while (stack.Count > 0)
        {
            var (node, path) = stack.Pop();
            foreach (var child in node.Children)
            {
                var childPath = path + "\\" + child.Name;
                map[childPath] = (child.IsDirectory, child.Size, child.Attributes & (child.IsDirectory ? ComparedFolderAttributes : ComparedFileAttributes), child.Flags, child.Modified, child.Attributes);
                if (child.IsDirectory)
                {
                    stack.Push((child, childPath));
                }
            }
        }

        return map;
    }

    private static string Differences(
        Dictionary<string, (bool IsDirectory, long Size, FileAttributes Attributes, NodeFlags Flags, DateTime Modified, FileAttributes Raw)> normal,
        Dictionary<string, (bool IsDirectory, long Size, FileAttributes Attributes, NodeFlags Flags, DateTime Modified, FileAttributes Raw)> fast)
    {
        var examples = new List<string>();
        int missing = 0, extra = 0, kind = 0, size = 0, attributes = 0, flags = 0, dates = 0;

        void Example(string text)
        {
            if (examples.Count < 8)
            {
                examples.Add(text);
            }
        }

        foreach (var (path, expected) in normal)
        {
            if (!fast.TryGetValue(path, out var actual))
            {
                missing++;
                Example($"MISSING in fast scan: {path}");
                continue;
            }

            var detail = $"{path} | normal: dir={expected.IsDirectory} size={expected.Size} attr={(int)expected.Raw:X} flags={expected.Flags} date={expected.Modified:O}"
                         + $" | fast: dir={actual.IsDirectory} size={actual.Size} attr={(int)actual.Raw:X} flags={actual.Flags} date={actual.Modified:O}";
            if (actual.IsDirectory != expected.IsDirectory)
            {
                kind++;
                Example("KIND " + detail);
            }
            else if (actual.Size != expected.Size)
            {
                size++;
                Example("SIZE " + detail);
            }
            else if (actual.Attributes != expected.Attributes)
            {
                attributes++;
                Example("ATTR " + detail);
            }
            else if (actual.Flags != expected.Flags)
            {
                flags++;
                Example("FLAGS " + detail);
            }
            else if (expected.Modified != default && actual.Modified != default
                     && (expected.Modified - actual.Modified).Duration() > TimeSpan.FromSeconds(3))
            {
                dates++;
                Example("DATE " + detail);
            }
        }

        foreach (var path in fast.Keys.Where(p => !normal.ContainsKey(p)))
        {
            extra++;
            Example($"EXTRA in fast scan: {path}");
        }

        var total = missing + extra + kind + size + attributes + flags + dates;
        return total == 0
            ? string.Empty
            : $"{total} differences (missing {missing}, extra {extra}, kind {kind}, size {size}, attributes {attributes}, flags {flags}, dates {dates}). First ones:\n"
              + string.Join("\n", examples);
    }

    [Fact]
    public async Task FastScan_GivesTheSameTreeAsTheNormalScan_ForTrickyFiles()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        CreateTestFiles();
        var normal = await new DiskScanner().ScanAsync(_dir);

        // Wait until what the fast scan reads from the disk has caught up with the files just created.
        ScanResult? fast = null;
        for (var attempt = 0; attempt < 6; attempt++)
        {
            FlushVolume(_dir);
            fast = FastScan(_dir);
            if (fast is null || (fast.Root.FileCount == normal.Root.FileCount && fast.Root.Size == normal.Root.Size))
            {
                break;
            }

            Thread.Sleep(2000);
        }

        if (fast is null)
        {
            return;
        }

        Assert.Equal(ScanMode.Mft, fast.Mode);
        var differences = Differences(Flatten(normal.Root), Flatten(fast.Root));
        Assert.True(differences.Length == 0, differences);
        Assert.Equal(normal.Root.Size, fast.Root.Size);
        Assert.Equal(normal.Root.FileCount, fast.Root.FileCount);
        Assert.Equal(normal.Root.DirectoryCount, fast.Root.DirectoryCount);
        Assert.Equal(_dir, fast.Root.Name);
    }

    [Fact]
    public async Task FastScan_GivesTheSameTreeAsTheNormalScan_ForARealProgramFolder()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");
        if (!Directory.Exists(folder))
        {
            return;
        }

        var normal = await new DiskScanner().ScanAsync(folder);
        var fast = FastScan(folder);
        if (fast is null)
        {
            return;
        }

        Assert.True(normal.Root.FileCount > 1000, "The comparison folder is unexpectedly small.");
        var differences = Differences(Flatten(normal.Root), Flatten(fast.Root));
        Assert.True(differences.Length == 0, differences);
        Assert.Equal(normal.Root.Size, fast.Root.Size);
    }

    [Fact]
    public void FastScan_ReadsAWholeDrive()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        var fast = FastScan(drive);
        if (fast is null)
        {
            return;
        }

        Assert.Equal(ScanMode.Mft, fast.Mode);
        Assert.True(fast.Root.FileCount > 50_000, $"Only {fast.Root.FileCount} files found");
        var windows = fast.Root.Children.Single(c => c.Name.Equals("Windows", StringComparison.OrdinalIgnoreCase));
        Assert.True(windows.Size > 500L * 1024 * 1024);
        Assert.Contains(fast.Root.Children, c => c.Name.Equals("Users", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FastScan_CanBeCancelled()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = FastScan(Path.GetPathRoot(Environment.SystemDirectory)!, cts.Token);

        if (result is not null)
        {
            Assert.True(result.Cancelled);
            Assert.Empty(result.Root.Children);
        }
    }

    [Fact]
    public void FastScan_IsNotUsedForNetworkPaths()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var outcome = MftScanner.TryScan(@"\\localhost\share", null, default);

        Assert.Null(outcome.Result);
        Assert.Equal(MftFallbackReason.NetworkPath, outcome.Reason);
    }

    [Fact]
    public async Task Scanner_UsesTheFastScanOnRequest_AndExplainsWhenItDoesNot()
    {
        Put("a.bin", Bytes(1000));
        Put(Path.Combine("sub", "b.bin"), Bytes(2000));

        var normal = await new DiskScanner().ScanAsync(_dir);
        Assert.Equal(ScanMode.Standard, normal.Mode);
        Assert.Null(normal.MftFallback);

        var withOwners = await new DiskScanner().ScanAsync(_dir, new ScanOptions { UseMft = true, ReadOwners = true });
        Assert.Equal(ScanMode.Standard, withOwners.Mode);
        Assert.Equal(MftFallbackReason.OwnersRequested, withOwners.MftFallback);

        if (OperatingSystem.IsWindows())
        {
            FlushVolume(_dir);
            var requested = await new DiskScanner().ScanAsync(_dir, new ScanOptions { UseMft = true });
            if (requested.Mode == ScanMode.Standard)
            {
                Assert.False(InCi, $"The fast scan fell back: {requested.MftFallback} {requested.MftFallbackDetail}");
            }
            else
            {
                Assert.Equal(3000, requested.Root.Size);
            }
        }
    }
}
