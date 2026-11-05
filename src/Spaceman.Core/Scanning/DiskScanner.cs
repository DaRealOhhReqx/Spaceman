using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Enumeration;
using Spaceman.Core.Model;

namespace Spaceman.Core.Scanning;

public sealed record ScanProgress(long Files, long Directories, long Bytes, long Errors, string CurrentDirectory);

public sealed record ScanError(string Path, string Message);

public sealed class ScanOptions
{
    /// <summary>Number of folders read in parallel. Network shares tolerate (and need) more than local disks.</summary>
    public int MaxDegreeOfParallelism { get; init; } = Math.Clamp(Environment.ProcessorCount * 2, 4, 32);
}

public sealed class ScanResult
{
    public required Node Root { get; init; }
    public required string Source { get; init; }
    public required DateTime StartedUtc { get; init; }
    public required TimeSpan Duration { get; init; }

    /// <summary>True if the scan was cancelled; the tree then only contains what was read so far.</summary>
    public bool Cancelled { get; init; }

    public required IReadOnlyList<ScanError> Errors { get; init; }
}

/// <summary>
/// Scans a folder tree (local path, mapped drive or UNC path) with several worker threads and
/// builds an in-memory <see cref="Node"/> tree. Read-only: nothing on disk is changed.
/// </summary>
public sealed class DiskScanner
{
    // Windows cloud-file attributes (OneDrive etc.): file content is not stored locally.
    private const FileAttributes CloudMask = FileAttributes.Offline | (FileAttributes)0x00400000 | (FileAttributes)0x00040000;

    private static readonly EnumerationOptions EnumOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
        BufferSize = 64 * 1024,
    };

    private readonly record struct Entry(
        string Name,
        bool IsDirectory,
        long Length,
        FileAttributes Attributes,
        DateTime Created,
        DateTime Modified,
        DateTime Accessed);

    private sealed class ScanState
    {
        public long Files;
        public long Directories;
        public long Bytes;
        public long Pending;
        public long ErrorCount;
        public string Current = string.Empty;
        public readonly ConcurrentQueue<ScanError> Errors = new();

        public void AddError(string path, string message)
        {
            Errors.Enqueue(new ScanError(path, message));
            Interlocked.Increment(ref ErrorCount);
        }

        public ScanProgress Snapshot() => new(
            Interlocked.Read(ref Files),
            Interlocked.Read(ref Directories),
            Interlocked.Read(ref Bytes),
            Interlocked.Read(ref ErrorCount),
            Current);
    }

    public Task<ScanResult> ScanAsync(
        string path,
        ScanOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Run(path, options ?? new ScanOptions(), progress, cancellationToken));
    }

    private static ScanResult Run(string path, ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var rootPath = NormalizeRoot(path);
        if (!Directory.Exists(rootPath))
        {
            throw new DirectoryNotFoundException(rootPath);
        }

        var startedUtc = DateTime.UtcNow;
        var stopwatch = Stopwatch.StartNew();

        var root = new Node(rootPath, true, null);
        try
        {
            var info = new DirectoryInfo(rootPath);
            root.Created = info.CreationTimeUtc;
            root.Modified = info.LastWriteTimeUtc;
            root.Accessed = info.LastAccessTimeUtc;
            root.Attributes = info.Attributes;
        }
        catch (Exception)
        {
            // Root metadata is cosmetic; the scan itself reports real access problems.
        }

        var state = new ScanState { Current = rootPath };
        using var queue = new BlockingCollection<Node>();
        state.Pending = 1;
        queue.Add(root);

        using var timer = progress is null
            ? null
            : new Timer(_ => progress.Report(state.Snapshot()), null, 200, 200);

        // Dedicated threads: workers block on disk/network I/O, the thread pool would ramp up too slowly.
        var workers = new Task[Math.Max(1, options.MaxDegreeOfParallelism)];
        for (var i = 0; i < workers.Length; i++)
        {
            workers[i] = Task.Factory.StartNew(
                () => Worker(queue, state, ct),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        Task.WaitAll(workers);
        timer?.Dispose();
        progress?.Report(state.Snapshot());

        TreeAggregator.Aggregate(root);
        stopwatch.Stop();

        return new ScanResult
        {
            Root = root,
            Source = rootPath,
            StartedUtc = startedUtc,
            Duration = stopwatch.Elapsed,
            Cancelled = ct.IsCancellationRequested,
            Errors = state.Errors.ToArray(),
        };
    }

    private static void Worker(BlockingCollection<Node> queue, ScanState state, CancellationToken ct)
    {
        try
        {
            foreach (var dir in queue.GetConsumingEnumerable(ct))
            {
                try
                {
                    ScanDirectory(dir, queue, state);
                }
                finally
                {
                    if (Interlocked.Decrement(ref state.Pending) == 0)
                    {
                        queue.CompleteAdding();
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled: the partial tree is returned.
        }
    }

    private static void ScanDirectory(Node dir, BlockingCollection<Node> queue, ScanState state)
    {
        var fullPath = dir.FullPath;
        state.Current = fullPath;

        try
        {
            var entries = new FileSystemEnumerable<Entry>(
                fullPath,
                static (ref FileSystemEntry e) => new Entry(
                    e.FileName.ToString(),
                    e.IsDirectory,
                    e.IsDirectory ? 0 : e.Length,
                    e.Attributes,
                    e.CreationTimeUtc.UtcDateTime,
                    e.LastWriteTimeUtc.UtcDateTime,
                    e.LastAccessTimeUtc.UtcDateTime),
                EnumOptions);

            foreach (var e in entries)
            {
                var child = new Node(e.Name, e.IsDirectory, dir)
                {
                    Created = e.Created,
                    Modified = e.Modified,
                    Accessed = e.Accessed,
                    Attributes = e.Attributes,
                };

                if (e.IsDirectory)
                {
                    dir.AddChild(child);
                    Interlocked.Increment(ref state.Directories);

                    if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        // Junctions and symlinks are not followed (avoids loops and double counting).
                        child.Flags |= NodeFlags.ReparsePoint;
                    }
                    else
                    {
                        Interlocked.Increment(ref state.Pending);
                        queue.Add(child);
                    }
                }
                else
                {
                    var size = e.Length;
                    if ((e.Attributes & CloudMask) != 0)
                    {
                        child.Flags |= NodeFlags.CloudPlaceholder;
                        size = 0;
                    }

                    child.Size = size;
                    dir.AddChild(child);
                    Interlocked.Increment(ref state.Files);
                    Interlocked.Add(ref state.Bytes, size);
                }
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            dir.Flags |= NodeFlags.AccessDenied;
            state.AddError(fullPath, ex.Message);
        }
        catch (Exception ex)
        {
            dir.Flags |= NodeFlags.ReadError;
            state.AddError(fullPath, ex.Message);
        }
    }

    private static string NormalizeRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path is empty.", nameof(path));
        }

        path = path.Trim().Trim('"');

        // "C:" alone means "current folder on C:"; a drive root is what is meant.
        if (path.Length == 2 && path[1] == ':')
        {
            path += Path.DirectorySeparatorChar;
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
}
