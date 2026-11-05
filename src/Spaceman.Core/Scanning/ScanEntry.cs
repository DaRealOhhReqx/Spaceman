using System.IO.Enumeration;

namespace Spaceman.Core.Scanning;

/// <summary>One file or folder as reported by a directory listing.</summary>
public readonly record struct ScanEntry(
    string Name,
    bool IsDirectory,
    long Length,
    FileAttributes Attributes,
    DateTime Created,
    DateTime Modified,
    DateTime Accessed);

/// <summary>Lists the content of one folder. Replaceable so the scanner can be tested without a disk.</summary>
public interface IDirectoryLister
{
    /// <summary>Lists a folder. May throw while enumerating (access denied, network errors, ...).</summary>
    IEnumerable<ScanEntry> List(string path);
}

/// <summary>The real file system. Uses the low-level enumerator, which returns size and dates without extra calls per file.</summary>
public sealed class FileSystemLister : IDirectoryLister
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
        BufferSize = 64 * 1024,
    };

    public IEnumerable<ScanEntry> List(string path) => new FileSystemEnumerable<ScanEntry>(
        path,
        static (ref FileSystemEntry e) => new ScanEntry(
            e.FileName.ToString(),
            e.IsDirectory,
            e.IsDirectory ? 0 : e.Length,
            e.Attributes,
            e.CreationTimeUtc.UtcDateTime,
            e.LastWriteTimeUtc.UtcDateTime,
            e.LastAccessTimeUtc.UtcDateTime),
        Options);
}
