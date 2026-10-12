using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Writes a minimal but structurally valid PC .dat file (header, tables, data, names).</summary>
public sealed class DatFileBuilder
{
    private readonly List<(Tag Tag, string? Name, byte[]? Payload, InstanceFlags Flags)> _instances = new();

    public ulong TemplateChecksum { get; set; } = InstanceFile.PcTemplateChecksum;
    public uint Version { get; set; } = InstanceFile.VersionVR31;

    /// <summary>Adds an instance; <paramref name="payload"/> excludes the 8-byte instance header. Returns its index.</summary>
    public int Add(string tag, string? name, byte[] payload)
    {
        _instances.Add((Tag.Parse(tag), name, payload, name is null ? InstanceFlags.Unnamed : InstanceFlags.None));
        return _instances.Count - 1;
    }

    public int AddPlaceholder(string tag, string name)
    {
        _instances.Add((Tag.Parse(tag), name, null, InstanceFlags.Placeholder));
        return _instances.Count - 1;
    }

    public byte[] Build()
    {
        var names = new MemoryStream();
        var data = new MemoryStream();
        var descriptors = new List<(Tag Tag, int DataOffset, int NameOffset, int Size, InstanceFlags Flags)>();
        for (int i = 0; i < _instances.Count; i++)
        {
            var (tag, name, payload, flags) = _instances[i];
            int nameOffset = 0;
            if (name is not null)
            {
                nameOffset = (int)names.Length;
                names.Write(Encoding.Latin1.GetBytes(name));
                names.WriteByte(0);
            }

            int dataOffset = 0, size = 0;
            if (payload is not null)
            {
                int start = (int)data.Length;
                data.Write(BitConverter.GetBytes(Link.Encode(i)));
                data.Write(BitConverter.GetBytes(0x02000001));
                data.Write(payload);
                while (data.Length % 4 != 0) data.WriteByte(0);
                dataOffset = start + 8;
                size = 8 + payload.Length;
            }
            descriptors.Add((tag, dataOffset, nameOffset, size, flags));
        }

        var named = _instances.Select((x, i) => (x, i)).Where(p => p.x.Name is not null).Select(p => p.i).ToList();
        var templates = _instances.GroupBy(x => x.Tag).Select(g => (Tag: g.Key, Count: g.Count())).ToList();
        int tablesEnd = 0x40 + descriptors.Count * 20 + named.Count * 8 + templates.Count * 16;
        int dataTableOffset = Align(tablesEnd);
        int nameTableOffset = Align(dataTableOffset + (int)data.Length);
        var file = new byte[nameTableOffset + (int)names.Length];
        var s = file.AsSpan();

        BinaryPrimitives.WriteUInt64LittleEndian(s, TemplateChecksum);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x08..], Version);
        BinaryPrimitives.WriteUInt64LittleEndian(s[0x0C..], InstanceFile.Signature);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x14..], descriptors.Count);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x18..], named.Count);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1C..], templates.Count);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x20..], dataTableOffset);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x24..], (int)data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x28..], nameTableOffset);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x2C..], (int)names.Length);

        int at = 0x40;
        foreach (var d in descriptors)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(s[at..], d.Tag.Value);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 4)..], d.DataOffset);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 8)..], d.NameOffset);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 12)..], d.Size);
            BinaryPrimitives.WriteUInt32LittleEndian(s[(at + 16)..], (uint)d.Flags);
            at += 20;
        }
        foreach (int index in named)
        {
            BinaryPrimitives.WriteInt32LittleEndian(s[at..], index);
            at += 8;
        }
        foreach (var t in templates)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(s[(at + 8)..], t.Tag.Value);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 12)..], t.Count);
            at += 16;
        }

        data.ToArray().CopyTo(file, dataTableOffset);
        names.ToArray().CopyTo(file, nameTableOffset);
        return file;
    }

    private static int Align(int value) => (value + 31) & ~31;
}
