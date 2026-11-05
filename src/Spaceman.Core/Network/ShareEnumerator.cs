using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Spaceman.Core.Network;

/// <param name="Name">Share name, e.g. "Daten" or "C$".</param>
/// <param name="Remark">Description given by the administrator.</param>
/// <param name="IsSpecial">Administrative share (name ends with $, e.g. C$, ADMIN$).</param>
public sealed record ShareInfo(string Name, string Remark, bool IsSpecial);

/// <summary>Lists the disk shares of a server (what <c>net view \\server</c> shows).</summary>
[SupportedOSPlatform("windows")]
public static class ShareEnumerator
{
    private const uint ShareTypeDisk = 0;
    private const uint ShareTypeMask = 0xFF;
    private const uint ShareTypeSpecial = 0x80000000;

    /// <param name="server">Server name without slashes, e.g. "fileserver" or "localhost".</param>
    /// <param name="includeSpecial">Also return administrative shares such as C$.</param>
    /// <exception cref="Win32Exception">The server could not be reached or refused access.</exception>
    public static IReadOnlyList<ShareInfo> List(string server, bool includeSpecial = false)
    {
        server = server.Trim().TrimStart('\\', '/');
        var result = new List<ShareInfo>();
        var resume = 0;

        while (true)
        {
            var status = NetShareEnum($@"\\{server}", 1, out var buffer, -1, out var read, out _, ref resume);
            const int errorMoreData = 234;
            if (status != 0 && status != errorMoreData)
            {
                throw new Win32Exception(status);
            }

            try
            {
                var size = Marshal.SizeOf<ShareInfo1>();
                for (var i = 0; i < read; i++)
                {
                    var info = Marshal.PtrToStructure<ShareInfo1>(buffer + i * size);
                    var isDisk = (info.Type & ShareTypeMask) == ShareTypeDisk;
                    var isSpecial = (info.Type & ShareTypeSpecial) != 0 || (info.NetName?.EndsWith('$') ?? false);
                    if (isDisk && (includeSpecial || !isSpecial))
                    {
                        result.Add(new ShareInfo(info.NetName ?? string.Empty, info.Remark ?? string.Empty, isSpecial));
                    }
                }
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                {
                    _ = NetApiBufferFree(buffer);
                }
            }

            if (status == 0)
            {
                break;
            }
        }

        return result.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShareInfo1
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? NetName;

        public uint Type;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Remark;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetShareEnum(
        [MarshalAs(UnmanagedType.LPWStr)] string serverName,
        int level,
        out IntPtr buffer,
        int preferredMaxLength,
        out int entriesRead,
        out int totalEntries,
        ref int resumeHandle);

    [DllImport("netapi32.dll")]
    private static extern int NetApiBufferFree(IntPtr buffer);
}
