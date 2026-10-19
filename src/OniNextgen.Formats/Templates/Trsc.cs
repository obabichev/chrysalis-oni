using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>A class's aiming-screen list (ONCC 0xC8C): uint16 count at 0x1E, raw TRAS links at 0x20.</summary>
public static class Trsc
{
    public static readonly Tag Id = Tag.Parse("TRSC");

    /// <summary>The raw TRAS links, in list order.</summary>
    public static IReadOnlyList<int> ReadScreens(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 4);
        var links = new int[count];
        for (int i = 0; i < count; i++) links[i] = r.ReadInt32(0x20 + i * 4);
        return links;
    }
}

/// <summary>
/// One aiming screen (docs/formats/weapons.md §3.2): a raw TRAM link to its pose grid, the yaw step (radians) and frame
/// count to the left and to the right of the centre column, and the pitch step and frame count down and up.
/// </summary>
public sealed record TrasRecord(int Animation, float LeftStep, float RightStep, int LeftFrames, int RightFrames,
    float DownStep, float UpStep, int DownFrames, int UpFrames);

/// <summary>Aiming screen: TRAM link 0x08, left/right step 0x0C/0x10, left/right frames 0x14/0x16, down/up step 0x18/0x1C, down/up frames 0x20/0x22.</summary>
public static class Tras
{
    public static readonly Tag Id = Tag.Parse("TRAS");

    public static TrasRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new TrasRecord(r.ReadInt32(0x08), r.ReadSingle(0x0C), r.ReadSingle(0x10), r.ReadUInt16(0x14), r.ReadUInt16(0x16),
            r.ReadSingle(0x18), r.ReadSingle(0x1C), r.ReadUInt16(0x20), r.ReadUInt16(0x22));
    }
}
