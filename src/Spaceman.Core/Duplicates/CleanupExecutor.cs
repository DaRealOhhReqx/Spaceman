using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Spaceman.Core.Export;
using Spaceman.Core.Model;
using Spaceman.Core.Network;

namespace Spaceman.Core.Duplicates;

public enum CleanupOutcome
{
    /// <summary>Moved to the recycle bin (can be restored).</summary>
    Recycled,

    /// <summary>Deleted permanently.</summary>
    Deleted,

    /// <summary>Not deleted: the file changed since the scan or differs from the kept copy.</summary>
    SkippedChanged,

    /// <summary>Not deleted: the file (or the kept copy) no longer exists.</summary>
    SkippedMissing,

    /// <summary>Not deleted: the operation failed (no permission, file in use, no recycle bin, ...).</summary>
    Failed,
}

/// <param name="KeptCopy">Path of the copy that stays.</param>
/// <param name="Message">Explanation for everything that is not a success; null otherwise.</param>
/// <param name="Node">The file in the scanned tree (not written to the log).</param>
public sealed record CleanupEntry(
    DateTime TimeUtc,
    CleanupOutcome Outcome,
    string Path,
    long Size,
    string KeptCopy,
    string? Message,
    Node? Node);

public sealed record CleanupProgress(int Done, int Total, string Current);

public sealed class CleanupReport
{
    public required IReadOnlyList<CleanupEntry> Entries { get; init; }

    /// <summary>True if the user cancelled; files that were not processed yet are not listed.</summary>
    public bool Cancelled { get; init; }

    private static bool IsRemoved(CleanupEntry e) => e.Outcome is CleanupOutcome.Recycled or CleanupOutcome.Deleted;

    public int DeletedCount => Entries.Count(IsRemoved);

    public long FreedBytes => Entries.Where(IsRemoved).Sum(e => e.Size);

    public int SkippedCount => Entries.Count(e => e.Outcome is CleanupOutcome.SkippedChanged or CleanupOutcome.SkippedMissing);

    public int FailedCount => Entries.Count(e => e.Outcome == CleanupOutcome.Failed);

    /// <summary>Files that are really gone and must be removed from the scanned tree.</summary>
    public IReadOnlyList<Node> RemovedNodes => Entries.Where(e => IsRemoved(e) && e.Node is not null).Select(e => e.Node!).ToList();

    /// <summary>Files that are no longer on the disk (deleted now, or found missing). They must leave the scanned tree.</summary>
    public IReadOnlyList<Node> GoneNodes => Entries
        .Where(e => (IsRemoved(e) || e.Outcome == CleanupOutcome.SkippedMissing) && e.Node is not null)
        .Select(e => e.Node!)
        .ToList();
}

/// <summary>Removes one file. Replaceable, so the safety checks can be tested without deleting anything.</summary>
public interface IFileRemover
{
    /// <summary>Deletes the file or moves it to the recycle bin. Throws if that is not possible.</summary>
    void Remove(string path, bool toRecycleBin);
}

/// <summary>
/// Carries out a <see cref="CleanupPlan"/>. Before each deletion it checks that the file still exists and is unchanged
/// since the scan, and compares it byte by byte with the copy that stays. Anything doubtful is skipped, not deleted.
/// </summary>
public sealed class CleanupExecutor
{
    /// <summary>Timestamps may differ by this much (file systems store them with different precision).</summary>
    private static readonly TimeSpan TimestampTolerance = TimeSpan.FromSeconds(2);

    private readonly IFileRemover _remover;
    private readonly Func<string, bool> _isNetworkPath;

    public CleanupExecutor(IFileRemover remover, Func<string, bool>? isNetworkPath = null)
    {
        _remover = remover;
        _isNetworkPath = isNetworkPath ?? (path => NetworkPaths.IsUnc(path) || NetworkPaths.IsNetworkDrive(path));
    }

    public CleanupReport Execute(
        CleanupPlan plan,
        bool toRecycleBin,
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var entries = new List<CleanupEntry>();
        var total = plan.FilesToDelete;
        var done = 0;
        var cancelled = false;

        foreach (var action in plan.Actions)
        {
            var keeperPath = action.Keep.FullPath;
            var keeperProblem = CheckUnchanged(action.Keep, keeperPath);

            foreach (var file in action.Delete)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                var path = file.FullPath;
                progress?.Report(new CleanupProgress(done, total, path));
                entries.Add(ProcessFile(file, path, action.Keep, keeperPath, keeperProblem, toRecycleBin));
                done++;
            }

            if (cancelled)
            {
                break;
            }
        }

        progress?.Report(new CleanupProgress(done, total, string.Empty));
        return new CleanupReport { Entries = entries, Cancelled = cancelled };
    }

    private CleanupEntry ProcessFile(
        Node file,
        string path,
        Node keeper,
        string keeperPath,
        (CleanupOutcome Outcome, string Message)? keeperProblem,
        bool toRecycleBin)
    {
        CleanupEntry Result(CleanupOutcome outcome, string? message = null) =>
            new(DateTime.UtcNow, outcome, path, file.Size, keeperPath, message, file);

        if (keeperProblem is { } problem)
        {
            return Result(problem.Outcome, "Kept copy: " + problem.Message);
        }

        if (CheckUnchanged(file, path) is { } changed)
        {
            return Result(changed.Outcome, changed.Message);
        }

        try
        {
            if (!FileComparer.AreEqual(keeperPath, path))
            {
                return Result(CleanupOutcome.SkippedChanged, "Content differs from the kept copy.");
            }
        }
        catch (Exception ex)
        {
            return Result(CleanupOutcome.Failed, "Comparison failed: " + ex.Message);
        }

        if (toRecycleBin && _isNetworkPath(path))
        {
            return Result(CleanupOutcome.Failed, "There is no recycle bin on network drives. Choose permanent deletion to remove this file.");
        }

        try
        {
            _remover.Remove(path, toRecycleBin);
        }
        catch (Exception ex)
        {
            return Result(CleanupOutcome.Failed, ex.Message);
        }

        return Result(toRecycleBin ? CleanupOutcome.Recycled : CleanupOutcome.Deleted);
    }

    /// <summary>Null if the file exists with the size and date seen during the scan; otherwise why it must not be touched.</summary>
    private static (CleanupOutcome Outcome, string Message)? CheckUnchanged(Node node, string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return (CleanupOutcome.SkippedMissing, "The file no longer exists.");
            }

            if (info.Length != node.Size || (info.LastWriteTimeUtc - node.Modified).Duration() > TimestampTolerance)
            {
                return (CleanupOutcome.SkippedChanged, "The file changed since the scan.");
            }

            return null;
        }
        catch (Exception ex)
        {
            return (CleanupOutcome.Failed, ex.Message);
        }
    }
}

/// <summary>Compares the content of two files byte by byte.</summary>
public static class FileComparer
{
    private const int BufferSize = 1024 * 1024;

    public static bool AreEqual(string pathA, string pathB)
    {
        const FileShare share = FileShare.ReadWrite | FileShare.Delete;
        using var a = File.OpenHandle(pathA, FileMode.Open, FileAccess.Read, share, FileOptions.SequentialScan);
        using var b = File.OpenHandle(pathB, FileMode.Open, FileAccess.Read, share, FileOptions.SequentialScan);

        var length = RandomAccess.GetLength(a);
        if (length != RandomAccess.GetLength(b))
        {
            return false;
        }

        var bufferA = ArrayPool<byte>.Shared.Rent(BufferSize);
        var bufferB = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long offset = 0;
            while (offset < length)
            {
                var wanted = (int)Math.Min(BufferSize, length - offset);
                var readA = FileHasher.ReadFully(a, bufferA.AsSpan(0, wanted), offset);
                var readB = FileHasher.ReadFully(b, bufferB.AsSpan(0, wanted), offset);
                if (readA != readB || readA == 0 || !bufferA.AsSpan(0, readA).SequenceEqual(bufferB.AsSpan(0, readB)))
                {
                    return false;
                }

                offset += readA;
            }

            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bufferA);
            ArrayPool<byte>.Shared.Return(bufferB);
        }
    }
}

/// <summary>Deletes files for real: permanently, or via the Windows recycle bin.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsFileRemover : IFileRemover
{
    public void Remove(string path, bool toRecycleBin)
    {
        if (toRecycleBin)
        {
            RecycleBin.Delete(path);
        }
        else
        {
            File.Delete(path);
        }
    }
}

/// <summary>Moves files to the recycle bin through the Windows shell.</summary>
[SupportedOSPlatform("windows")]
public static class RecycleBin
{
    private const uint FoDelete = 3;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;
    private const ushort FofWantNukeWarning = 0x4000;

    /// <exception cref="IOException">The file could not be moved to the recycle bin (it is NOT deleted permanently then).</exception>
    public static void Delete(string path)
    {
        if (!Environment.Is64BitProcess)
        {
            throw new PlatformNotSupportedException("Recycle bin support needs a 64-bit process.");
        }

        var fullPath = Path.GetFullPath(path).Replace('/', '\\');
        var operation = new ShFileOpStruct
        {
            wFunc = FoDelete,
            pFrom = fullPath + "\0", // the shell wants a list ending with two null characters; the marshaller adds the second one
            fFlags = (ushort)(FofAllowUndo | FofNoConfirmation | FofNoErrorUi | FofSilent | FofWantNukeWarning),
        };

        var result = SHFileOperation(ref operation);
        if (result != 0)
        {
            throw new IOException($"The recycle bin refused the file (code 0x{result:X}).");
        }

        if (operation.fAnyOperationsAborted)
        {
            throw new IOException("Moving the file to the recycle bin was cancelled.");
        }

        if (File.Exists(fullPath))
        {
            throw new IOException("The file is still in place after moving it to the recycle bin.");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;

        public ushort fFlags;

        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;

        public IntPtr hNameMappings;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShFileOpStruct fileOp);
}

/// <summary>Writes the result of a cleanup as CSV, so there is a record of everything that was removed.</summary>
public static class CleanupLog
{
    private static readonly string[] Headers = { "Time", "Result", "Path", "Size (bytes)", "Kept copy", "Note" };

    public static void Write(TextWriter writer, CleanupReport report, char delimiter)
    {
        var rows = report.Entries.Select(e => (IReadOnlyList<string>)new[]
        {
            e.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
            e.Outcome.ToString(),
            e.Path,
            e.Size.ToString(System.Globalization.CultureInfo.InvariantCulture),
            e.KeptCopy,
            e.Message ?? string.Empty,
        });
        CsvTable.Write(writer, Headers, rows, delimiter);
    }

    /// <summary>Writes the log file (UTF-8 with BOM).</summary>
    public static void Export(string filePath, CleanupReport report, char delimiter)
    {
        using var writer = new StreamWriter(filePath, false, new System.Text.UTF8Encoding(true));
        Write(writer, report, delimiter);
    }
}
