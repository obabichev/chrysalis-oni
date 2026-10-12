using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Character class: only the fields milestone 2 needs (docs/formats/characters.md, "Fields"). Link fields hold raw
/// links. <see cref="Raw"/> keeps the whole instance (8-byte header included) for the fields not decoded yet.
/// </summary>
public sealed record OnccRecord(int BodySet, int BodyTextures, float MinBodySize, float MaxBodySize, int Animations,
    int AimingScreens, byte[] Raw);

public static class Oncc
{
    public static readonly Tag Id = Tag.Parse("ONCC");

    /// <summary>The last real field ends here; most instances are 0xCA0 bytes with padding.</summary>
    public const int MinSize = 0xC98;

    public static OnccRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccRecord(
            BodySet: r.ReadInt32(0xC3C),
            BodyTextures: r.ReadInt32(0xC40),
            MinBodySize: r.ReadSingle(0xC60),
            MaxBodySize: r.ReadSingle(0xC64),
            Animations: r.ReadInt32(0xC88),
            AimingScreens: r.ReadInt32(0xC8C),
            Raw: instance.Data.ToArray());
    }
}
