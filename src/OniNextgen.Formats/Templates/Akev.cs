using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Level environment. Link fields hold raw links (resolve via LevelFiles). Only what rendering needs.</summary>
public sealed record AkevRecord(
    int Points, int Planes, int TexCoords, int Quads, int QuadTextures, int Textures,
    Vector3 BoundsMin, Vector3 BoundsMax);

public static class Akev
{
    public static readonly Tag Id = Tag.Parse("AKEV");

    public static AkevRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new AkevRecord(
            Points: r.ReadInt32(0x08),
            Planes: r.ReadInt32(0x0C),
            TexCoords: r.ReadInt32(0x10),
            Quads: r.ReadInt32(0x14),
            QuadTextures: r.ReadInt32(0x18),
            Textures: r.ReadInt32(0x24),
            BoundsMin: r.ReadVector3(0x4C),
            BoundsMax: r.ReadVector3(0x58));
    }
}
