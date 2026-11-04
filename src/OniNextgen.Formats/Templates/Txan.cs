using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// An animated texture's frame list. <see cref="FrameLinks"/>[0] is empty in all the data: frame 0 is the TXMP that links
/// this TXAN (textures.md, Animation).
/// </summary>
public sealed record TxanRecord(int TicksPerFrame, IReadOnlyList<int> FrameLinks);

public static class Txan
{
    public static readonly Tag Id = Tag.Parse("TXAN");

    public static TxanRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var links = new int[count];
        for (int i = 0; i < count; i++) links[i] = r.ReadInt32(0x20 + 4 * i);
        return new TxanRecord(r.ReadUInt16(0x14), links);
    }
}
