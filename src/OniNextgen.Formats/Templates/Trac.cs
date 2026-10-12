using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>One collection entry: selection weight and a raw TRAM link.</summary>
public readonly record struct TracEntry(ushort Weight, int Animation);

/// <summary>Animation collection: raw parent TRAC link (0 = root) and entries.</summary>
public sealed record TracRecord(int Parent, TracEntry[] Entries);

/// <summary>Parent link at 0x18, uint16 entry count at 0x1E, 12-byte entries at 0x20 (weight, runtime, runtime, TRAM link).</summary>
public static class Trac
{
    public static readonly Tag Id = Tag.Parse("TRAC");

    public static TracRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 12);
        var entries = new TracEntry[count];
        for (int i = 0; i < count; i++) entries[i] = new TracEntry(r.ReadUInt16(0x20 + i * 12), r.ReadInt32(0x28 + i * 12));
        return new TracRecord(r.ReadInt32(0x18), entries);
    }
}
