using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Level environment. Link fields hold raw links (resolve via LevelFiles). Only what rendering and collision need.
/// QuadGroupList and QuadGroupIds are two parallel IDXA: quad indices and the script group id (env_show) of each.
/// </summary>
public sealed record AkevRecord(
    int Points, int Planes, int TexCoords, int Quads, int QuadTextures, int Textures,
    Vector3 BoundsMin, Vector3 BoundsMax, int QuadGroupList = 0, int QuadGroupIds = 0);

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
            BoundsMax: r.ReadVector3(0x58),
            QuadGroupList: r.ReadInt32(0x30),
            QuadGroupIds: r.ReadInt32(0x34));
    }
}
