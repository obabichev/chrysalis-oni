using System.Buffers.Binary;
using System.Text;

namespace OniNextgen.Formats.Container;

/// <summary>One parsed .dat instance file (PC format, version VR31). Immutable and thread-safe after parsing.</summary>
public sealed class InstanceFile : IDisposable
{
    public const ulong PcTemplateChecksum = 0x0003BCDF33DC271FUL;
    public const uint VersionVR31 = 0x56523331;
    public const ulong Signature = 0x0008001000140040UL;

    private const int HeaderSize = 0x40;
    private const int DescriptorSize = 20;
    private const int NameDescriptorSize = 8;
    private const int TemplateDescriptorSize = 16;
    private const int InstanceHeaderSize = 8;

    private readonly byte[] _bytes;
    private readonly Dictionary<string, int> _byName = new(StringComparer.Ordinal);

    private InstanceFile(string fileName, byte[] bytes, InstanceDescriptor[] instances, RawFile? raw)
    {
        FileName = fileName;
        _bytes = bytes;
        Instances = instances;
        Raw = raw;
        foreach (var d in instances)
            if (d.Name is not null && !d.IsPlaceholder)
                _byName.TryAdd(d.Name, d.Index);
    }

    public string FileName { get; }
    public IReadOnlyList<InstanceDescriptor> Instances { get; }

    /// <summary>The matching .raw file, or null if it is missing.</summary>
    public RawFile? Raw { get; }

    public static InstanceFile Open(string datPath) => Open(datPath, null);

    /// <param name="onRawOpened">Test hook, called with the sibling .raw once it is open.</param>
    internal static InstanceFile Open(string datPath, Action<RawFile>? onRawOpened)
    {
        var bytes = File.ReadAllBytes(datPath);
        var rawPath = FindSiblingRaw(datPath);
        var raw = rawPath is null ? null : RawFile.Open(rawPath);
        try
        {
            if (raw is not null) onRawOpened?.Invoke(raw);
            return Parse(Path.GetFileName(datPath), bytes, raw);
        }
        catch
        {
            raw?.Dispose();
            throw;
        }
    }

    /// <summary>The "&lt;stem&gt;.raw" file next to the .dat, matched case-insensitively (LEVEL1_FINAL.DAT + LEVEL1_FINAL.RAW).</summary>
    private static string? FindSiblingRaw(string datPath)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(datPath))!;
        string wanted = Path.GetFileNameWithoutExtension(datPath) + ".raw";
        foreach (var file in Directory.EnumerateFiles(dir))
            if (string.Equals(Path.GetFileName(file), wanted, StringComparison.OrdinalIgnoreCase))
                return file;
        return null;
    }

    public static InstanceFile Parse(string fileName, byte[] bytes, RawFile? raw = null)
    {
        if (bytes.Length < HeaderSize)
            throw new OniFormatException(fileName, $"file too small for header ({bytes.Length} bytes)");

        var span = bytes.AsSpan();
        ulong checksum = BinaryPrimitives.ReadUInt64LittleEndian(span);
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(span[0x08..]);
        ulong signature = BinaryPrimitives.ReadUInt64LittleEndian(span[0x0C..]);
        int instanceCount = BinaryPrimitives.ReadInt32LittleEndian(span[0x14..]);
        int nameCount = BinaryPrimitives.ReadInt32LittleEndian(span[0x18..]);
        int templateCount = BinaryPrimitives.ReadInt32LittleEndian(span[0x1C..]);
        int dataTableOffset = BinaryPrimitives.ReadInt32LittleEndian(span[0x20..]);
        int dataTableSize = BinaryPrimitives.ReadInt32LittleEndian(span[0x24..]);
        int nameTableOffset = BinaryPrimitives.ReadInt32LittleEndian(span[0x28..]);
        int nameTableSize = BinaryPrimitives.ReadInt32LittleEndian(span[0x2C..]);

        if (checksum != PcTemplateChecksum)
            throw new OniFormatException(fileName,
                $"unsupported template checksum 0x{checksum:X16} (expected PC retail 0x{PcTemplateChecksum:X16})", offset: 0);
        if (version != VersionVR31)
            throw new OniFormatException(fileName, $"unsupported version 0x{version:X8} (expected VR31)", offset: 0x08);
        if (signature != Signature)
            throw new OniFormatException(fileName, $"bad header signature 0x{signature:X16}", offset: 0x0C);

        long tablesEnd = HeaderSize + (long)instanceCount * DescriptorSize + (long)nameCount * NameDescriptorSize
                         + (long)templateCount * TemplateDescriptorSize;
        if (instanceCount < 0 || nameCount < 0 || templateCount < 0 || tablesEnd > bytes.Length)
            throw new OniFormatException(fileName, "descriptor tables exceed file size", offset: 0x14);
        CheckTable(fileName, "data table", dataTableOffset, dataTableSize, bytes.Length, 0x20);
        CheckTable(fileName, "name table", nameTableOffset, nameTableSize, bytes.Length, 0x28);

        var names = span.Slice(nameTableOffset, nameTableSize);
        var instances = new InstanceDescriptor[instanceCount];
        for (int i = 0; i < instanceCount; i++)
        {
            int at = HeaderSize + i * DescriptorSize;
            var tag = new Tag(BinaryPrimitives.ReadUInt32LittleEndian(span[at..]));
            int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(span[(at + 4)..]);
            int nameOffset = BinaryPrimitives.ReadInt32LittleEndian(span[(at + 8)..]);
            int size = BinaryPrimitives.ReadInt32LittleEndian(span[(at + 12)..]);
            var flags = (InstanceFlags)BinaryPrimitives.ReadUInt32LittleEndian(span[(at + 16)..]);

            string? name = (flags & InstanceFlags.Unnamed) != 0
                ? null
                : ReadName(fileName, names, nameOffset, i, tag, at);

            int dataStart = 0;
            if (size != 0)
            {
                long start = (long)dataTableOffset + dataOffset - InstanceHeaderSize;
                if (size < InstanceHeaderSize || dataOffset < InstanceHeaderSize
                    || start + size > (long)dataTableOffset + dataTableSize)
                    throw new OniFormatException(fileName,
                        $"instance data (offset 0x{dataOffset:X}, size {size}) outside the data table", i, tag, at);
                dataStart = (int)start;
            }
            instances[i] = new InstanceDescriptor(i, tag, name, dataStart, size, flags);
        }

        return new InstanceFile(fileName, bytes, instances, raw);
    }

    public bool TryFind(string fullName, out int index) => _byName.TryGetValue(fullName, out index);

    /// <summary>The instance's bytes including its 8-byte header; empty for placeholders.</summary>
    public ReadOnlySpan<byte> GetData(int index)
    {
        var d = Instances[index];
        return d.Size == 0 ? ReadOnlySpan<byte>.Empty : _bytes.AsSpan(d.DataStart, d.Size);
    }

    public void Dispose() => Raw?.Dispose();

    private static void CheckTable(string fileName, string what, int offset, int size, int fileLength, int headerOffset)
    {
        if (offset < 0 || size < 0 || (long)offset + size > fileLength)
            throw new OniFormatException(fileName, $"{what} (0x{offset:X}, {size} bytes) outside the file", offset: headerOffset);
    }

    private static string ReadName(string fileName, ReadOnlySpan<byte> names, int nameOffset, int index, Tag tag, int at)
    {
        if (nameOffset < 0 || nameOffset >= names.Length)
            throw new OniFormatException(fileName, $"name offset 0x{nameOffset:X} outside the name table", index, tag, at);
        var rest = names[nameOffset..];
        int end = rest.IndexOf((byte)0);
        if (end < 0)
            throw new OniFormatException(fileName, "unterminated name", index, tag, at);
        return Encoding.Latin1.GetString(rest[..end]);
    }
}
