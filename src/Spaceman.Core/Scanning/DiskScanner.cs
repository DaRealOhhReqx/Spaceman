using System.Collections.Concurrent;
using System.Diagnostics;
using Spaceman.Core.Model;
using Spaceman.Core.Network;
using Spaceman.Core.Scanning.Mft;

namespace Spaceman.Core.Scanning;

public enum ScanPhase
{
    /// <summary>Folders and files are being read.</summary>
    Reading,

    /// <summary>All files are read; owner SIDs are being turned into names (can take a while for domain accounts).</summary>
    ResolvingOwners,
}

public sealed record ScanProgress(
    long Files,
    long Directories,
    long Bytes,
    long Errors,
    string CurrentDirectory,
    ScanPhase Phase = ScanPhase.Reading,
    long Retries = 0);

public sealed record ScanError(string Path, string Message);

/// <summary>How a scan was carried out.</summary>
public enum ScanMode
{
    /// <summary>Folder by folder (works everywhere).</summary>
    Standard,

    /// <summary>Fast scan: the NTFS master file table was read directly.</summary>
    Mft,
}

public sealed class ScanOptions
{
    /// <summary>Number of folders read in parallel. Network shares are latency-bound and need more than local disks.</summary>
    public int MaxDegreeOfParallelism { get; init; } = LocalParallelism;

    /// <summary>Also read the owner of every file and folder. Slower, especially over the network.</summary>
    public bool ReadOwners { get; init; }

    /// <summary>
    /// Try the fast scan via the NTFS master file table (administrator rights, local NTFS drive, no owners).
    /// If it is not possible the normal scan runs and the result says why.
    /// </summary>
    public bool UseMft { get; init; }

    /// <summary>How often a folder read is repeated after a network hiccup (0 = never).</summary>
    public int RetryAttempts { get; init; } = 3;

    /// <summary>Wait before the first retry; doubles with every further attempt.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(400);

    public static int LocalParallelism => Math.Clamp(Environment.ProcessorCount * 2, 4, 32);

    public static int NetworkParallelism => 24;

    /// <summary>Options suited to the path: more parallel reads for UNC paths and network drives.</summary>
    public static ScanOptions ForPath(string path, bool readOwners = false, bool useMft = false)
    {
        var network = NetworkPaths.IsUnc(path) || NetworkPaths.IsNetworkDrive(path);
        return new ScanOptions
        {
            MaxDegreeOfParallelism = network ? NetworkParallelism : LocalParallelism,
            ReadOwners = readOwners,
            UseMft = useMft,
        };
    }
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

    /// <summary>Owners found in the scan; <see cref="Node.OwnerId"/> is an index into this list. Empty if owners were not read.</summary>
    public IReadOnlyList<OwnerInfo> Owners { get; init; } = Array.Empty<OwnerInfo>();

    /// <summary>How many folder reads had to be repeated because of network problems.</summary>
    public long Retries { get; init; }

    public ScanMode Mode { get; init; }

    /// <summary>Set if the fast scan was requested but the normal scan ran instead.</summary>
    public MftFallbackReason? MftFallback { get; init; }

    public string? MftFallbackDetail { get; init; }
}

/// <summary>
/// Scans a folder tree (local path, mapped drive or UNC path) with several worker threads and
/// builds an in-memory <see cref="Node"/> tree. Read-only: nothing on disk is changed.
/// </summary>
public sealed class DiskScanner
{
    // Windows cloud-file attributes (OneDrive etc.): file content is not stored locally.
    private const FileAttributes CloudMask = FileAttributes.Offline | (FileAttributes)0x00400000 | (FileAttributes)0x00040000;

    private readonly IDirectoryLister _lister;
    private readonly IOwnerProvider? _ownerProvider;

    public DiskScanner()
        : this(null, null)
    {
    }

    /// <param name="lister">Directory listing to use; null = the real file system.</param>
    /// <param name="ownerProvider">Owner reader to use when owners are requested; null = Windows' NTFS owners.</param>
    public DiskScanner(IDirectoryLister? lister, IOwnerProvider? ownerProvider = null)
    {
        _lister = lister ?? new FileSystemLister();
        _ownerProvider = ownerProvider;
    }

    private sealed class ScanState
    {
        public long Files;
        public long Directories;
        public long Bytes;
        public long Pending;
        public long ErrorCount;
        public long Retries;
        public string Current = string.Empty;
        public volatile ScanPhase Phase = ScanPhase.Reading;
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
            Current,
            Phase,
            Interlocked.Read(ref Retries));
    }

    private sealed class ScanContext
    {
        public required BlockingCollection<Node> Queue { get; init; }
        public required ScanState State { get; init; }
        public required ScanOptions Options { get; init; }
        public required CancellationToken Token { get; init; }
        public IOwnerProvider? OwnerProvider { get; init; }
        public OwnerCollector? Owners { get; init; }
    }

    public Task<ScanResult> ScanAsync(
        string path,
        ScanOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Run(path, options ?? new ScanOptions(), progress, cancellationToken));
    }

    private ScanResult Run(string path, ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var rootPath = NormalizeRoot(path);
        if (!Directory.Exists(rootPath))
        {
            throw new DirectoryNotFoundException(rootPath);
        }

        MftFallbackReason? mftFallback = null;
        string? mftDetail = null;
        if (options.UseMft)
        {
            if (options.ReadOwners)
            {
                mftFallback = MftFallbackReason.OwnersRequested;
            }
            else if (OperatingSystem.IsWindows())
            {
                var outcome = MftScanner.TryScan(rootPath, progress, ct);
                if (outcome.Result is { } fast)
                {
                    return fast;
                }

                mftFallback = outcome.Reason;
                mftDetail = outcome.Detail;
            }
            else
            {
                mftFallback = MftFallbackReason.NotWindows;
            }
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

        IOwnerProvider? ownerProvider = null;
        if (options.ReadOwners)
        {
            ownerProvider = _ownerProvider ?? CreateDefaultOwnerProvider();
        }

        var state = new ScanState { Current = rootPath };
        using var queue = new BlockingCollection<Node>();
        var context = new ScanContext
        {
            Queue = queue,
            State = state,
            Options = options,
            Token = ct,
            OwnerProvider = ownerProvider,
            Owners = ownerProvider is null ? null : new OwnerCollector(),
        };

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
                () => Worker(context),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        Task.WaitAll(workers);

        IReadOnlyList<OwnerInfo> owners = Array.Empty<OwnerInfo>();
        if (ownerProvider is not null && context.Owners is not null)
        {
            state.Phase = ScanPhase.ResolvingOwners;
            owners = ResolveOwners(context.Owners.Sids, ownerProvider);
        }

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
            Owners = owners,
            Retries = Interlocked.Read(ref state.Retries),
            MftFallback = mftFallback,
            MftFallbackDetail = mftDetail,
        };
    }

    private static IOwnerProvider? CreateDefaultOwnerProvider()
    {
        return OperatingSystem.IsWindows() ? new WindowsOwnerProvider() : null;
    }

    private static IReadOnlyList<OwnerInfo> ResolveOwners(IReadOnlyList<string> sids, IOwnerProvider provider)
    {
        var names = new string[sids.Count];
        Parallel.For(
            0,
            sids.Count,
            new ParallelOptions { MaxDegreeOfParallelism = 8 },
            i => names[i] = ResolveWithTimeout(provider, sids[i], TimeSpan.FromSeconds(10)));
        return sids.Select((sid, i) => new OwnerInfo(sid, names[i])).ToList();
    }

    /// <summary>Looking up a domain account can hang for a long time; the SID itself is shown after the timeout.</summary>
    private static string ResolveWithTimeout(IOwnerProvider provider, string sid, TimeSpan timeout)
    {
        try
        {
            var task = Task.Run(() => provider.ResolveName(sid));
            return task.Wait(timeout) && !string.IsNullOrWhiteSpace(task.Result) ? task.Result : sid;
        }
        catch (Exception)
        {
            return sid;
        }
    }

    private void Worker(ScanContext context)
    {
        try
        {
            foreach (var dir in context.Queue.GetConsumingEnumerable(context.Token))
            {
                try
                {
                    ScanDirectory(dir, context);
                }
                finally
                {
                    if (Interlocked.Decrement(ref context.State.Pending) == 0)
                    {
                        context.Queue.CompleteAdding();
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled: the partial tree is returned.
        }
    }

    private void ScanDirectory(Node dir, ScanContext context)
    {
        var state = context.State;
        var fullPath = dir.FullPath;
        state.Current = fullPath;

        // Read the whole listing first. If the connection drops half-way, the folder is read again from
        // scratch, so nothing is counted twice and no half-finished subfolders are queued.
        var entries = new List<ScanEntry>();
        Exception? failure = null;
        var attempts = 0;
        while (true)
        {
            entries.Clear();
            failure = null;
            try
            {
                foreach (var entry in _lister.List(fullPath))
                {
                    entries.Add(entry);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            if (failure is null
                || attempts >= context.Options.RetryAttempts
                || context.Token.IsCancellationRequested
                || !TransientErrors.IsTransient(failure))
            {
                break;
            }

            attempts++;
            Interlocked.Increment(ref state.Retries);
            var delay = TimeSpan.FromTicks(context.Options.RetryDelay.Ticks << (attempts - 1));
            if (context.Token.WaitHandle.WaitOne(delay))
            {
                break; // cancelled while waiting
            }
        }

        foreach (var entry in entries)
        {
            var child = new Node(entry.Name, entry.IsDirectory, dir)
            {
                Created = entry.Created,
                Modified = entry.Modified,
                Accessed = entry.Accessed,
                Attributes = entry.Attributes,
            };

            var isLink = entry.IsDirectory && (entry.Attributes & FileAttributes.ReparsePoint) != 0;
            if (context.OwnerProvider is { } provider && context.Owners is { } owners && !isLink)
            {
                var sid = provider.GetOwnerSid(Path.Join(fullPath, entry.Name), entry.IsDirectory);
                if (sid is not null)
                {
                    child.OwnerId = owners.GetId(sid);
                }
            }

            if (entry.IsDirectory)
            {
                dir.AddChild(child);
                Interlocked.Increment(ref state.Directories);

                if (isLink)
                {
                    // Junctions and symlinks are not followed (avoids loops and double counting).
                    child.Flags |= NodeFlags.ReparsePoint;
                }
                else
                {
                    Interlocked.Increment(ref state.Pending);
                    context.Queue.Add(child);
                }
            }
            else
            {
                var size = entry.Length;
                if ((entry.Attributes & CloudMask) != 0)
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

        if (failure is not null)
        {
            dir.Flags |= failure is UnauthorizedAccessException ? NodeFlags.AccessDenied : NodeFlags.ReadError;
            var message = attempts > 0 ? $"{failure.Message} ({attempts + 1}×)" : failure.Message;
            state.AddError(fullPath, message);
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
