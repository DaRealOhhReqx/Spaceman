using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Spaceman.Core.Duplicates;

/// <summary>Identifies the physical file behind a path. Two paths with the same identity are hard links to the same data.</summary>
public readonly record struct FileIdentity(uint VolumeSerial, ulong FileIndex);

public interface IFileIdentityProvider
{
    /// <summary>The identity of the file, or null if it cannot be determined (then the file counts as unique).</summary>
    FileIdentity? Get(string path);
}

/// <summary>Reads the NTFS file index. Hard links share it: deleting one of them frees no space.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsFileIdentityProvider : IFileIdentityProvider
{
    public FileIdentity? Get(string path)
    {
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (!GetFileInformationByHandle(handle, out var info))
            {
                return null;
            }

            return new FileIdentity(info.VolumeSerialNumber, ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow);
        }
        catch (Exception)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public FileTime CreationTime;
        public FileTime LastAccessTime;
        public FileTime LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation information);
}
