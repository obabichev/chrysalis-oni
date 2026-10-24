using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Level environment. Link fields hold raw links (resolve via LevelFiles). Only what rendering and collision need.
/// QuadGroupList and QuadGroupIds are two parallel IDXA: quad indices and the script group id (env_show) of each.
/// Bnvs (AKVA), BnvSides (AKBA) and Adjacencies (AKAA) are the navigation volumes, their sides and the ghost-quad
/// connections between them, BspNodes (AKBP) the BSP trees that say which points lie in a BNV (docs/formats/ai.md §5).
/// </summary>
public sealed record AkevRecord(
    int Points, int Planes, int TexCoords, int Quads, int QuadTextures, int Textures,
    Vector3 BoundsMin, Vector3 BoundsMax, int QuadGroupList = 0, int QuadGroupIds = 0,
    int Bnvs = 0, int BnvSides = 0, int Adjacencies = 0, int BspNodes = 0);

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
            QuadGroupIds: r.ReadInt32(0x34),
            Bnvs: r.ReadInt32(0x28),
            BnvSides: r.ReadInt32(0x2C),
            Adjacencies: r.ReadInt32(0x44),
            BspNodes: r.ReadInt32(0x38));
    }
}
