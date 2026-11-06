using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Spaceman.Core.Model;
using Spaceman.Core.Network;

namespace Spaceman.Core.Scanning.Mft;

/// <summary>Why the fast scan was not used (the normal scan ran instead).</summary>
public enum MftFallbackReason
{
    NotWindows,
    NetworkPath,
    NotNtfs,
    NotElevated,

    /// <summary>Owners are read per file, which the master file table does not contain.</summary>
    OwnersRequested,

    /// <summary>Something went wrong; see the detail text.</summary>
    Error,
}

/// <param name="Result">The scan, or null if the fast scan could not be used.</param>
/// <param name="Reason">Why it could not be used (only if <paramref name="Result"/> is null).</param>
/// <param name="Detail">Error message for <see cref="MftFallbackReason.Error"/>.</param>
public sealed record MftOutcome(ScanResult? Result, MftFallbackReason? Reason, string? Detail);

/// <summary>
/// Fast scan of a local NTFS drive: reads the master file table (the list of all files that NTFS keeps) directly from
/// the volume instead of asking for every folder. Needs administrator rights. Falls back to the normal scan if anything
/// is not as expected.
/// </summary>
[SupportedOSPlatform("windows")]
public static class MftScanner
{
    private const uint FsctlGetNtfsVolumeData = 0x00090064;
    private const int RecordsPerChunk = 4096;

    private readonly record struct Geometry(int BytesPerCluster, int RecordSize, long ValidDataLength, long MftStartCluster);

    private sealed class Progress
    {
        public long RecordsDone;
        public long RecordsTotal;
        public readonly ScanCounters Counters = new();
    }

    /// <summary>Tries the fast scan of <paramref name="rootPath"/> (a folder on a local NTFS drive).</summary>
    public static MftOutcome TryScan(string rootPath, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        var fullPath = Path.GetFullPath(rootPath);

        if (NetworkPaths.IsUnc(fullPath))
        {
            return Unavailable(MftFallbackReason.NetworkPath);
        }

        var driveRoot = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(driveRoot) || driveRoot.Length < 3 || driveRoot[1] != ':')
        {
            return Unavailable(MftFallbackReason.NotNtfs);
        }

        try
        {
            var drive = new DriveInfo(driveRoot);
            if (drive.DriveType == DriveType.Network)
            {
                return Unavailable(MftFallbackReason.NetworkPath);
            }

            if (!string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
            {
                return Unavailable(MftFallbackReason.NotNtfs);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return Unavailable(MftFallbackReason.Error, ex.Message);
        }

        var state = new Progress();
        using var timer = progress is null
            ? null
            : new Timer(_ => progress.Report(Snapshot(state)), null, 200, 200);

        try
        {
            var normalizedRoot = Path.TrimEndingDirectorySeparator(fullPath);
            using var volume = File.OpenHandle(
                @"\\.\" + driveRoot.TrimEnd('\\'), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            var geometry = ReadGeometry(volume);
            var runs = ReadMftRuns(volume, geometry, out var mftSize);
            var records = Math.Min(mftSize, geometry.ValidDataLength) / geometry.RecordSize;
            state.RecordsTotal = records;

            var table = new MftTable(records);
            var damaged = ReadAllRecords(volume, geometry, runs, records, table, state, ct);
            if (ct.IsCancellationRequested)
            {
                return new MftOutcome(Cancelled(normalizedRoot, started, stopwatch), null, null);
            }

            var components = fullPath[driveRoot.Length..].Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var start = table.FindDirectory(components);
            var root = table.BuildTree(start, normalizedRoot, state.Counters);
            TreeAggregator.Aggregate(root);
            stopwatch.Stop();
            timer?.Dispose();
            progress?.Report(Snapshot(state));

            var errors = new List<ScanError>();
            if (damaged > 0)
            {
                errors.Add(new ScanError(driveRoot, $"{damaged} records of the master file table could not be read."));
            }

            return new MftOutcome(
                new ScanResult
                {
                    Root = root,
                    Source = normalizedRoot,
                    StartedUtc = started,
                    Duration = stopwatch.Elapsed,
                    Errors = errors,
                    Mode = ScanMode.Mft,
                },
                null,
                null);
        }
        catch (UnauthorizedAccessException)
        {
            return Unavailable(MftFallbackReason.NotElevated);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidDataException or OutOfMemoryException
                                       or Win32Exception or DirectoryNotFoundException or ArgumentException)
        {
            return Unavailable(MftFallbackReason.Error, ex.Message);
        }
    }

    private static MftOutcome Unavailable(MftFallbackReason reason, string? detail = null) => new(null, reason, detail);

    private static ScanResult Cancelled(string root, DateTime started, Stopwatch stopwatch) => new()
    {
        Root = new Node(root, true, null),
        Source = root,
        StartedUtc = started,
        Duration = stopwatch.Elapsed,
        Cancelled = true,
        Errors = Array.Empty<ScanError>(),
        Mode = ScanMode.Mft,
    };

    private static ScanProgress Snapshot(Progress state)
    {
        var total = Interlocked.Read(ref state.RecordsTotal);
        var done = Interlocked.Read(ref state.RecordsDone);
        var percent = total > 0 ? (int)(100 * done / total) : 0;
        return new ScanProgress(
            Interlocked.Read(ref state.Counters.Files),
            Interlocked.Read(ref state.Counters.Directories),
            Interlocked.Read(ref state.Counters.Bytes),
            0,
            $"$MFT {percent} %");
    }

    private static Geometry ReadGeometry(SafeFileHandle volume)
    {
        var buffer = new byte[256];
        if (!DeviceIoControl(volume, FsctlGetNtfsVolumeData, IntPtr.Zero, 0, buffer, buffer.Length, out _, IntPtr.Zero))
        {
            throw new IOException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        var bytesPerCluster = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(0x2C));
        var recordSize = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(0x30));
        var validLength = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(0x38));
        var mftStart = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(0x40));
        if (bytesPerCluster < 512 || recordSize < 1024 || recordSize > 65536 || recordSize % 512 != 0 || mftStart <= 0 || validLength <= 0)
        {
            throw new InvalidDataException("The volume reports an unexpected NTFS layout.");
        }

        return new Geometry(bytesPerCluster, recordSize, validLength, mftStart);
    }

    /// <summary>Reads the first record ($MFT itself) to learn where on the disk the table is stored.</summary>
    private static List<MftRun> ReadMftRuns(SafeFileHandle volume, Geometry geometry, out long mftSize)
    {
        var record = new byte[geometry.RecordSize];
        ReadFully(volume, record, geometry.MftStartCluster * geometry.BytesPerCluster);
        if (NtfsFormat.ApplyFixups(record) != FixupResult.Ok)
        {
            throw new InvalidDataException("The first record of the master file table is damaged.");
        }

        int offset = BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(0x14));
        while (offset + 24 <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(offset));
            if (type == 0xFFFFFFFF)
            {
                break;
            }

            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(offset + 4));
            if (length < 24 || offset + length > record.Length)
            {
                break;
            }

            if (type == 0x80 && record[offset + 9] == 0 && record[offset + 8] != 0)
            {
                mftSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(offset + 0x30));
                var runListOffset = BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(offset + 0x20));
                var runs = NtfsFormat.ParseRunList(record.AsSpan(offset + runListOffset, length - runListOffset));

                // A table that is split over several records (extension records) is not supported.
                var clusters = runs.Sum(r => r.Length);
                if (runs.Count == 0 || runs.Any(r => r.Lcn < 0) || clusters * geometry.BytesPerCluster < mftSize)
                {
                    throw new NotSupportedException("The master file table is fragmented in a way that is not supported.");
                }

                return runs;
            }

            offset += length;
        }

        throw new InvalidDataException("The master file table has no data stream.");
    }

    /// <summary>Reads all records in large chunks and feeds them to the table. Returns how many records were damaged.</summary>
    private static long ReadAllRecords(
        SafeFileHandle volume,
        Geometry geometry,
        List<MftRun> runs,
        long records,
        MftTable table,
        Progress state,
        CancellationToken ct)
    {
        var recordSize = geometry.RecordSize;
        var buffer = new byte[recordSize * RecordsPerChunk];
        long damaged = 0;
        long number = 0;
        var runIndex = 0;
        long runStart = 0; // logical byte offset (inside the table) where the current run begins

        while (number < records && !ct.IsCancellationRequested)
        {
            var count = (int)Math.Min(RecordsPerChunk, records - number);
            ReadLogical(volume, geometry, runs, ref runIndex, ref runStart, number * recordSize, buffer.AsSpan(0, count * recordSize));

            for (var i = 0; i < count; i++)
            {
                var record = buffer.AsSpan(i * recordSize, recordSize);
                switch (NtfsFormat.ApplyFixups(record))
                {
                    case FixupResult.Ok:
                        table.AddRecord(record, number + i);
                        break;
                    case FixupResult.Damaged:
                        damaged++;
                        break;
                }
            }

            number += count;
            Interlocked.Exchange(ref state.RecordsDone, number);
        }

        return damaged;
    }

    /// <summary>Reads bytes of the (possibly fragmented) table by its logical offset.</summary>
    private static void ReadLogical(
        SafeFileHandle volume,
        Geometry geometry,
        List<MftRun> runs,
        ref int runIndex,
        ref long runStart,
        long offset,
        Span<byte> destination)
    {
        if (offset < runStart)
        {
            runIndex = 0;
            runStart = 0;
        }

        while (!destination.IsEmpty)
        {
            if (runIndex >= runs.Count)
            {
                throw new IOException("Read beyond the end of the master file table.");
            }

            var runBytes = runs[runIndex].Length * geometry.BytesPerCluster;
            if (offset >= runStart + runBytes)
            {
                runStart += runBytes;
                runIndex++;
                continue;
            }

            var within = offset - runStart;
            var take = (int)Math.Min(destination.Length, runBytes - within);
            ReadFully(volume, destination[..take], runs[runIndex].Lcn * geometry.BytesPerCluster + within);
            destination = destination[take..];
            offset += take;
        }
    }

    private static void ReadFully(SafeFileHandle volume, Span<byte> buffer, long offset)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = RandomAccess.Read(volume, buffer[total..], offset + total);
            if (read == 0)
            {
                throw new IOException("Unexpected end of the volume.");
            }

            total += read;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device,
        uint controlCode,
        IntPtr inBuffer,
        int inSize,
        byte[] outBuffer,
        int outSize,
        out int bytesReturned,
        IntPtr overlapped);
}
