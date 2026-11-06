using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Spaceman.Core.Network;

public sealed class NetworkConnectionException : Exception
{
    public NetworkConnectionException(int errorCode, string message)
        : base(message)
    {
        ErrorCode = errorCode;
    }

    /// <summary>The Win32 error code, e.g. 1326 = wrong user name or password, 1219 = already connected with other credentials.</summary>
    public int ErrorCode { get; }
}

/// <summary>
/// A temporary connection to a network share with explicit credentials (like <c>net use \\server\share /user:...</c>).
/// Disposing it disconnects again. The password is only passed to Windows, never stored by Spaceman.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NetworkConnection : IDisposable
{
    private const int ResourceTypeDisk = 1;
    private const int ConnectTemporary = 0x00000004;

    private readonly string _remoteName;
    private bool _disposed;

    private NetworkConnection(string remoteName)
    {
        _remoteName = remoteName;
    }

    /// <param name="remoteName">A share like <c>\\server\share</c> (or <c>\\server\IPC$</c> to list shares).</param>
    /// <param name="userName">Account, e.g. <c>DOMAIN\user</c> or <c>user@domain</c>. Empty = current account.</param>
    /// <param name="password">Password for the account.</param>
    /// <exception cref="NetworkConnectionException">Windows refused the connection; see <see cref="NetworkConnectionException.ErrorCode"/>.</exception>
    public static NetworkConnection Connect(string remoteName, string? userName, string? password)
    {
        var resource = new NetResource
        {
            Scope = 0,
            Type = ResourceTypeDisk,
            RemoteName = remoteName,
        };

        var result = WNetAddConnection2(
            ref resource,
            string.IsNullOrEmpty(password) ? null : password,
            string.IsNullOrEmpty(userName) ? null : userName,
            ConnectTemporary);
        if (result != 0)
        {
            throw new NetworkConnectionException(result, new Win32Exception(result).Message);
        }

        return new NetworkConnection(remoteName);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = WNetCancelConnection2(_remoteName, 0, false);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NetResource
    {
        public int Scope;
        public int Type;
        public int DisplayType;
        public int Usage;
        public string? LocalName;
        public string? RemoteName;
        public string? Comment;
        public string? Provider;
    }

    [DllImport("mpr.dll", CharSet = CharSet.Unicode, EntryPoint = "WNetAddConnection2W")]
    private static extern int WNetAddConnection2(ref NetResource netResource, string? password, string? userName, int flags);

    [DllImport("mpr.dll", CharSet = CharSet.Unicode, EntryPoint = "WNetCancelConnection2W")]
    private static extern int WNetCancelConnection2(string name, int flags, [MarshalAs(UnmanagedType.Bool)] bool force);
}
