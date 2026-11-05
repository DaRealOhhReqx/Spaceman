using System.Buffers;
using System.Security.Cryptography;
using System.IO.Hashing;
using Microsoft.Win32.SafeHandles;

namespace Spaceman.Core.Duplicates;

public enum HashKind
{
    /// <summary>xxHash 128-bit: very fast, not cryptographic. Enough to find candidates; deletion is verified byte by byte anyway.</summary>
    XxHash128,

    /// <summary>SHA-256: slower, cryptographic.</summary>
    Sha256,
}

/// <summary>Computes checksums of file content using positional reads (no stream state, safe for files that are in use).</summary>
internal static class FileHasher
{
    /// <summary>Size of the pieces read from the start and the end of a file for the quick check.</summary>
    public const int PartialBytes = 64 * 1024;

    private const int BufferSize = 1024 * 1024;

    /// <summary>Hash of the first and last <see cref="PartialBytes"/> of the file (the whole file if it is at most twice that long).</summary>
    public static string Partial(SafeFileHandle handle, long length, HashKind kind, Action<long>? onBytes = null)
    {
        using var hasher = Create(kind);
        var buffer = ArrayPool<byte>.Shared.Rent(PartialBytes);
        try
        {
            var head = ReadFully(handle, buffer.AsSpan(0, PartialBytes), 0);
            hasher.Append(buffer.AsSpan(0, head));
            onBytes?.Invoke(head);

            if (length > 2L * PartialBytes)
            {
                var tail = ReadFully(handle, buffer.AsSpan(0, PartialBytes), length - PartialBytes);
                hasher.Append(buffer.AsSpan(0, tail));
                onBytes?.Invoke(tail);
            }

            return hasher.Finish();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Hash of the whole file. Throws if the file's length changes while it is read.</summary>
    public static string Full(SafeFileHandle handle, long length, HashKind kind, CancellationToken ct, Action<long>? onBytes = null)
    {
        using var hasher = Create(kind);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long offset = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var read = RandomAccess.Read(handle, buffer.AsSpan(0, BufferSize), offset);
                if (read == 0)
                {
                    break;
                }

                hasher.Append(buffer.AsSpan(0, read));
                offset += read;
                onBytes?.Invoke(read);
            }

            if (offset != length)
            {
                throw new IOException("The file changed while it was being read.");
            }

            return hasher.Finish();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reads until the buffer is full or the file ends. Returns the number of bytes read.</summary>
    public static int ReadFully(SafeFileHandle handle, Span<byte> buffer, long offset)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = RandomAccess.Read(handle, buffer[total..], offset + total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static IHasher Create(HashKind kind) => kind == HashKind.Sha256 ? new Sha256Hasher() : new XxHasher();

    private interface IHasher : IDisposable
    {
        void Append(ReadOnlySpan<byte> data);

        string Finish();
    }

    private sealed class XxHasher : IHasher
    {
        private readonly XxHash128 _hash = new();

        public void Append(ReadOnlySpan<byte> data) => _hash.Append(data);

        public string Finish() => Convert.ToHexString(_hash.GetCurrentHash());

        public void Dispose()
        {
        }
    }

    private sealed class Sha256Hasher : IHasher
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public void Append(ReadOnlySpan<byte> data) => _hash.AppendData(data);

        public string Finish() => Convert.ToHexString(_hash.GetHashAndReset());

        public void Dispose() => _hash.Dispose();
    }
}
