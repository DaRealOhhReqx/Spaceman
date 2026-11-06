using System.Collections.Concurrent;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Spaceman.Core.Scanning;

/// <summary>An owner of files, as found in the file system's security information.</summary>
/// <param name="Sid">The security identifier, e.g. "S-1-5-32-544". Stable and unique.</param>
/// <param name="Name">Readable name, e.g. "BUILTIN\Administrators". Falls back to the SID if it cannot be resolved.</param>
public sealed record OwnerInfo(string Sid, string Name);

/// <summary>Reads who owns a file or folder. Replaceable so the scanner can be tested without Windows.</summary>
public interface IOwnerProvider
{
    /// <summary>The owner's SID, or null if it cannot be read (no permission, path too long, ...).</summary>
    string? GetOwnerSid(string path, bool isDirectory);

    /// <summary>Turns a SID into a readable account name. Must not throw; return the SID itself if unknown.</summary>
    string ResolveName(string sid);
}

/// <summary>Reads NTFS owners via the file security descriptor.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsOwnerProvider : IOwnerProvider
{
    public string? GetOwnerSid(string path, bool isDirectory)
    {
        try
        {
            FileSystemSecurity security = isDirectory
                ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Owner)
                : new FileInfo(path).GetAccessControl(AccessControlSections.Owner);
            return (security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)?.Value;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public string ResolveName(string sid)
    {
        try
        {
            return new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value;
        }
        catch (Exception)
        {
            return sid; // e.g. a deleted account or a domain that cannot be reached
        }
    }
}

/// <summary>Hands out small integer ids for SIDs while many scan threads work in parallel.</summary>
internal sealed class OwnerCollector
{
    private readonly ConcurrentDictionary<string, int> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _sids = new();
    private readonly object _lock = new();

    public int GetId(string sid)
    {
        if (_ids.TryGetValue(sid, out var id))
        {
            return id;
        }

        lock (_lock)
        {
            if (_ids.TryGetValue(sid, out id))
            {
                return id;
            }

            id = _sids.Count;
            _sids.Add(sid);
            _ids[sid] = id;
            return id;
        }
    }

    public IReadOnlyList<string> Sids
    {
        get
        {
            lock (_lock)
            {
                return _sids.ToArray();
            }
        }
    }
}
