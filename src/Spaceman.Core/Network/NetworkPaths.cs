namespace Spaceman.Core.Network;

/// <summary>Helpers for UNC paths (<c>\\server\share\folder</c>) and network drives. Pure string handling, works on every OS.</summary>
public static class NetworkPaths
{
    private const string LongUncPrefix = @"\\?\UNC\";
    private const string LongPrefix = @"\\?\";

    /// <summary>True for <c>\\server\share</c> and <c>\\?\UNC\server\share</c> style paths, but not for <c>\\?\C:\</c>.</summary>
    public static bool IsUnc(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        path = path.Trim();
        if (path.StartsWith(LongUncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (path.StartsWith(LongPrefix, StringComparison.Ordinal) || path.StartsWith("//?/", StringComparison.Ordinal))
        {
            return false;
        }

        return (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
               && Segments(path).Length >= 1;
    }

    /// <summary>The server name of a UNC path, or null if it is not a UNC path.</summary>
    public static string? GetServer(string? path)
    {
        if (!IsUnc(path))
        {
            return null;
        }

        var segments = Segments(path!);
        return segments.Length > 0 ? segments[0] : null;
    }

    /// <summary><c>\\server\share</c> of a UNC path, or null if the path has no share part.</summary>
    public static string? GetShareRoot(string? path)
    {
        if (!IsUnc(path))
        {
            return null;
        }

        var segments = Segments(path!);
        return segments.Length >= 2 ? $@"\\{segments[0]}\{segments[1]}" : null;
    }

    /// <summary>True for <c>\\server</c> (no share): such a path cannot be scanned, but its shares can be listed.</summary>
    public static bool IsServerOnly(string? path) => IsUnc(path) && Segments(path!).Length == 1;

    /// <summary>True if the path is on a mapped network drive such as <c>Z:\</c>. Always false on non-Windows systems.</summary>
    public static bool IsNetworkDrive(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            var root = Path.GetPathRoot(path.Trim());
            return !string.IsNullOrEmpty(root) && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The parts of a UNC path after the leading slashes: server, share, folders...</summary>
    private static string[] Segments(string path)
    {
        path = path.Trim();
        if (path.StartsWith(LongUncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            path = path[LongUncPrefix.Length..];
        }

        return path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
