using System.Buffers.Binary;

namespace Spaceman.Core.Scanning.Mft;

public enum FixupResult
{
    Ok,

    /// <summary>Not a file record (unused or zeroed space).</summary>
    NotARecord,

    /// <summary>A file record that is damaged or was being written.</summary>
    Damaged,
}

/// <param name="Lcn">First cluster of the run, or -1 for a sparse run (no data on disk).</param>
/// <param name="Length">Number of clusters.</param>
public readonly record struct MftRun(long Lcn, long Length);

/// <summary>Low-level parts of the NTFS on-disk format.</summary>
public static class NtfsFormat
{
    private const int SectorStride = 512;

    /// <summary>
    /// NTFS replaces the last two bytes of every 512-byte block of a record by a check value and keeps the real
    /// bytes in an "update sequence array". This puts the real bytes back (in place) and verifies the check values.
    /// </summary>
    public static FixupResult ApplyFixups(Span<byte> record)
    {
        if (record.Length < 48)
        {
            return FixupResult.NotARecord;
        }

        if (record[0] != (byte)'F' || record[1] != (byte)'I' || record[2] != (byte)'L' || record[3] != (byte)'E')
        {
            return record[0] == (byte)'B' && record[1] == (byte)'A' && record[2] == (byte)'A' && record[3] == (byte)'D'
                ? FixupResult.Damaged
                : FixupResult.NotARecord;
        }

        int usaOffset = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        int usaCount = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        if (usaCount < 2 || usaOffset < 42 || usaOffset + usaCount * 2 > record.Length || (usaCount - 1) * SectorStride < record.Length)
        {
            return FixupResult.Damaged;
        }

        var check = BinaryPrimitives.ReadUInt16LittleEndian(record[usaOffset..]);
        for (var i = 1; i < usaCount; i++)
        {
            var end = i * SectorStride - 2;
            if (end + 2 > record.Length)
            {
                break;
            }

            if (BinaryPrimitives.ReadUInt16LittleEndian(record[end..]) != check)
            {
                return FixupResult.Damaged; // torn write: the record is not consistent
            }

            record[end] = record[usaOffset + i * 2];
            record[end + 1] = record[usaOffset + i * 2 + 1];
        }

        return FixupResult.Ok;
    }

    /// <summary>
    /// Decodes a "data run list": pairs of (length, offset) with variable-sized numbers. The offset is relative to
    /// the previous run and signed. A run without an offset is sparse.
    /// </summary>
    public static List<MftRun> ParseRunList(ReadOnlySpan<byte> data)
    {
        var runs = new List<MftRun>();
        long lcn = 0;
        var position = 0;
        while (position < data.Length && data[position] != 0)
        {
            int header = data[position++];
            var lengthSize = header & 0x0F;
            var offsetSize = header >> 4;
            if (lengthSize == 0 || lengthSize > 8 || offsetSize > 8 || position + lengthSize + offsetSize > data.Length)
            {
                break;
            }

            long length = 0;
            for (var i = 0; i < lengthSize; i++)
            {
                length |= (long)data[position + i] << (8 * i);
            }

            position += lengthSize;

            if (offsetSize == 0)
            {
                runs.Add(new MftRun(-1, length));
                continue;
            }

            long delta = 0;
            for (var i = 0; i < offsetSize; i++)
            {
                delta |= (long)data[position + i] << (8 * i);
            }

            if (offsetSize < 8 && (data[position + offsetSize - 1] & 0x80) != 0)
            {
                delta |= -1L << (8 * offsetSize); // sign extension
            }

            position += offsetSize;
            lcn += delta;
            runs.Add(new MftRun(lcn, length));
        }

        return runs;
    }
}
