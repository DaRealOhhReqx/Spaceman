using System.Buffers.Binary;
using System.Text;
using Spaceman.Core.Model;

namespace Spaceman.Core.Scanning.Mft;

/// <summary>Counters that a long-running step updates so a timer can report progress.</summary>
public sealed class ScanCounters
{
    public long Files;
    public long Directories;
    public long Bytes;
}

/// <summary>
/// Collects what is needed from the NTFS master file table (one record per file or folder: names, parent folder, size,
/// dates, attributes) and builds the same <see cref="Node"/> tree the normal scanner produces.
/// </summary>
public sealed class MftTable
{
    /// <summary>The root directory of every NTFS volume is file record number 5.</summary>
    public const long RootRecord = 5;

    private const long ReferenceMask = 0x0000FFFFFFFFFFFF;
    private const ushort InUse = 0x0001;
    private const ushort DirectoryFlag = 0x0002;
    private const ushort HasSize = 0x8000; // our own flag: the unnamed data stream was seen
    private const FileAttributes CloudMask = FileAttributes.Offline | (FileAttributes)0x00400000 | (FileAttributes)0x00040000;

    private struct Entry
    {
        public ushort Flags;
        public uint Attributes;
        public long Created;
        public long Modified;
        public long Accessed;
        public long Size;
        public int FirstName; // index + 1 into _names, 0 = none
    }

    private struct NameEntry
    {
        public long Parent;
        public long Record;
        public string Text;
        public int NextOfRecord; // index + 1, 0 = end
        public int NextOfParent; // index + 1, 0 = end
    }

    private readonly Entry[] _entries;
    private readonly int[] _parentHead; // per folder record: first name entry in it (index + 1)
    private readonly List<NameEntry> _names;

    public MftTable(long recordCount)
    {
        if (recordCount < 1 || recordCount > int.MaxValue - 64)
        {
            throw new ArgumentOutOfRangeException(nameof(recordCount));
        }

        _entries = new Entry[recordCount];
        _parentHead = new int[recordCount];
        _names = new List<NameEntry>((int)Math.Min(recordCount + recordCount / 8, 50_000_000));
    }

    public long RecordCount => _entries.Length;

    /// <summary>Reads one file record (fixups already applied). Records that are not in use are ignored.</summary>
    public void AddRecord(ReadOnlySpan<byte> record, long number)
    {
        if (record.Length < 0x30 || record[0] != (byte)'F' || record[1] != (byte)'I' || record[2] != (byte)'L' || record[3] != (byte)'E')
        {
            return;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(record[0x16..]);
        if ((flags & InUse) == 0)
        {
            return;
        }

        // Large files can spread their attributes over "extension records"; those belong to their base record.
        var baseRecord = (long)(BinaryPrimitives.ReadUInt64LittleEndian(record[0x20..]) & ReferenceMask);
        var owner = baseRecord != 0 ? baseRecord : number;
        if (owner < 0 || owner >= _entries.Length)
        {
            return;
        }

        ref var entry = ref _entries[owner];
        if (baseRecord == 0)
        {
            entry.Flags = (ushort)((entry.Flags & HasSize) | flags);
        }

        var offset = (int)BinaryPrimitives.ReadUInt16LittleEndian(record[0x14..]);
        while (offset + 24 <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record[offset..]);
            if (type == 0xFFFFFFFF)
            {
                break;
            }

            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[(offset + 4)..]);
            if (length < 24 || offset + length > record.Length)
            {
                break;
            }

            var nonResident = record[offset + 8] != 0;
            var nameLength = record[offset + 9];
            if (type == 0x10 && !nonResident && baseRecord == 0)
            {
                ReadStandardInformation(record, offset, ref entry);
            }
            else if (type == 0x30 && !nonResident)
            {
                ReadFileName(record, offset, owner);
            }
            else if (type == 0x80 && nameLength == 0)
            {
                ReadData(record, offset, nonResident, ref entry);
            }

            offset += length;
        }
    }

    private static void ReadStandardInformation(ReadOnlySpan<byte> record, int offset, ref Entry entry)
    {
        var value = offset + BinaryPrimitives.ReadUInt16LittleEndian(record[(offset + 0x14)..]);
        if (value + 0x24 > record.Length)
        {
            return;
        }

        entry.Created = BinaryPrimitives.ReadInt64LittleEndian(record[value..]);
        entry.Modified = BinaryPrimitives.ReadInt64LittleEndian(record[(value + 0x08)..]);
        entry.Accessed = BinaryPrimitives.ReadInt64LittleEndian(record[(value + 0x18)..]);
        entry.Attributes = BinaryPrimitives.ReadUInt32LittleEndian(record[(value + 0x20)..]);
    }

    private void ReadFileName(ReadOnlySpan<byte> record, int offset, long owner)
    {
        var value = offset + BinaryPrimitives.ReadUInt16LittleEndian(record[(offset + 0x14)..]);
        if (value + 0x42 > record.Length)
        {
            return;
        }

        var namespaceId = record[value + 0x41];
        if (namespaceId == 2)
        {
            return; // the 8.3 alias of a file; its long name is a separate entry
        }

        var characters = record[value + 0x40];
        if (value + 0x42 + characters * 2 > record.Length)
        {
            return;
        }

        var parent = (long)(BinaryPrimitives.ReadUInt64LittleEndian(record[value..]) & ReferenceMask);
        var text = Encoding.Unicode.GetString(record.Slice(value + 0x42, characters * 2));
        var inRange = parent >= 0 && parent < _parentHead.Length;

        var name = new NameEntry
        {
            Parent = parent,
            Record = owner,
            Text = text,
            NextOfRecord = _entries[owner].FirstName,
            NextOfParent = inRange ? _parentHead[parent] : 0,
        };
        _names.Add(name);
        _entries[owner].FirstName = _names.Count;
        if (inRange)
        {
            _parentHead[parent] = _names.Count;
        }
    }

    private static void ReadData(ReadOnlySpan<byte> record, int offset, bool nonResident, ref Entry entry)
    {
        long size;
        if (nonResident)
        {
            // Only the first piece of a fragmented attribute (starting at cluster 0 of the stream) knows the size.
            if (BinaryPrimitives.ReadUInt64LittleEndian(record[(offset + 0x10)..]) != 0)
            {
                return;
            }

            size = (long)BinaryPrimitives.ReadUInt64LittleEndian(record[(offset + 0x30)..]);
        }
        else
        {
            size = BinaryPrimitives.ReadUInt32LittleEndian(record[(offset + 0x10)..]);
        }

        entry.Size = size;
        entry.Flags |= HasSize;
    }

    /// <summary>Finds a folder by its path below the volume root (without drive), e.g. ["Users", "me"].</summary>
    /// <exception cref="DirectoryNotFoundException">There is no such folder.</exception>
    public long FindDirectory(IEnumerable<string> components)
    {
        var current = RootRecord;
        foreach (var component in components)
        {
            var found = -1L;
            for (var n = _parentHead[current]; n != 0; n = _names[n - 1].NextOfParent)
            {
                var name = _names[n - 1];
                if (name.Record != name.Parent
                    && (_entries[name.Record].Flags & DirectoryFlag) != 0
                    && string.Equals(name.Text, component, StringComparison.OrdinalIgnoreCase))
                {
                    found = name.Record;
                    break;
                }
            }

            if (found < 0)
            {
                throw new DirectoryNotFoundException(component);
            }

            current = found;
        }

        return current;
    }

    /// <summary>
    /// Builds the tree below a folder. Like the normal scanner it does not follow junctions and symlinks, treats cloud
    /// placeholders as empty, shows hard links under every name and ignores alternate data streams.
    /// </summary>
    public Node BuildTree(long startRecord, string rootName, ScanCounters counters)
    {
        var root = new Node(rootName, true, null);
        Apply(root, in _entries[startRecord], isDirectory: true);

        var visited = new bool[_entries.Length];
        var stack = new Stack<(Node Node, long Record)>();
        stack.Push((root, startRecord));
        while (stack.Count > 0)
        {
            var (parentNode, record) = stack.Pop();
            if (visited[record])
            {
                continue;
            }

            visited[record] = true;
            for (var n = _parentHead[record]; n != 0; n = _names[n - 1].NextOfParent)
            {
                var name = _names[n - 1];
                if (name.Record == record)
                {
                    continue; // the root directory lists itself as "."
                }

                ref var entry = ref _entries[name.Record];
                if ((entry.Flags & InUse) == 0)
                {
                    continue;
                }

                var isDirectory = (entry.Flags & DirectoryFlag) != 0;
                var child = new Node(name.Text, isDirectory, parentNode);
                Apply(child, in entry, isDirectory);
                parentNode.AddChild(child);

                if (isDirectory)
                {
                    Interlocked.Increment(ref counters.Directories);
                    if (!child.Flags.HasFlag(NodeFlags.ReparsePoint))
                    {
                        stack.Push((child, name.Record));
                    }
                }
                else
                {
                    Interlocked.Increment(ref counters.Files);
                    Interlocked.Add(ref counters.Bytes, child.Size);
                }
            }
        }

        return root;
    }

    private static void Apply(Node node, in Entry entry, bool isDirectory)
    {
        var attributes = (FileAttributes)entry.Attributes;
        attributes = isDirectory ? attributes | FileAttributes.Directory : attributes & ~FileAttributes.Directory;
        node.Attributes = attributes;
        node.Created = FromFileTime(entry.Created);
        node.Modified = FromFileTime(entry.Modified);
        node.Accessed = FromFileTime(entry.Accessed);

        if (isDirectory)
        {
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                node.Flags |= NodeFlags.ReparsePoint;
            }

            return;
        }

        if ((attributes & CloudMask) != 0)
        {
            node.Flags |= NodeFlags.CloudPlaceholder;
            return;
        }

        node.Size = (entry.Flags & HasSize) != 0 ? entry.Size : 0;
    }

    private static DateTime FromFileTime(long fileTime) =>
        fileTime <= 0 || fileTime > 2650467743990000000L ? default : DateTime.FromFileTimeUtc(fileTime);
}
