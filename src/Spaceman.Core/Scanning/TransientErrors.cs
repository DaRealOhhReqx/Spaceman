namespace Spaceman.Core.Scanning;

/// <summary>Decides whether a failed folder read is worth repeating (connection hiccups) or final (access denied, folder gone).</summary>
public static class TransientErrors
{
    // Win32 error codes that typically mean "the network connection had a problem right now".
    private static readonly HashSet<int> NetworkCodes = new()
    {
        53,   // ERROR_BAD_NETPATH           network path not found (server busy / rebooting)
        54,   // ERROR_NETWORK_BUSY
        55,   // ERROR_DEV_NOT_EXIST         network resource no longer available
        56,   // ERROR_TOO_MANY_CMDS
        57,   // ERROR_ADAP_HDW_ERR
        58,   // ERROR_BAD_NET_RESP
        59,   // ERROR_UNEXP_NET_ERR
        64,   // ERROR_NETNAME_DELETED       connection dropped
        121,  // ERROR_SEM_TIMEOUT           timeout
        1167, // ERROR_DEVICE_NOT_CONNECTED
        1201, // ERROR_CONNECTION_UNAVAIL
        1225, // ERROR_CONNECTION_REFUSED
        1226, // ERROR_CONNECTION_ABORTED
        1231, // ERROR_NETWORK_UNREACHABLE
        1232, // ERROR_HOST_UNREACHABLE
        1236, // ERROR_CONNECTION_ABORTED
    };

    public static bool IsTransient(Exception exception)
    {
        if (exception is TimeoutException)
        {
            return true;
        }

        if (exception is UnauthorizedAccessException)
        {
            return false;
        }

        if (exception is IOException)
        {
            // Win32 errors are wrapped as HRESULT 0x8007xxxx; the low 16 bits are the Win32 code.
            var hresult = (uint)exception.HResult;
            if ((hresult & 0xFFFF0000u) == 0x80070000u)
            {
                return NetworkCodes.Contains((int)(hresult & 0xFFFF));
            }
        }

        return false;
    }
}
