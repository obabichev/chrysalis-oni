using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Level quad flags; names match OniSplit's XML export.</summary>
[Flags]
public enum GunkFlags : uint
{
    None = 0,
    DoorFrame = 0x1,
    Ghost = 0x2,
    StairsUp = 0x4,
    StairsDown = 0x8,
    Stairs = 0x10,
    Triangle = 0x40,
    Transparent = 0x80,
    TwoSided = 0x200,
    NoCollision = 0x800,
    Invisible = 0x2000,
    NoObjectCollision = 0x4000,
    NoCharacterCollision = 0x8000,
    NoOcclusion = 0x10000,
    Horizontal = 0x80000,
    Vertical = 0x100000,
    NoDecals = 0x800000,
    Furniture = 0x1000000,
    ProjectionBit0 = 0x2000000,
    ProjectionBit1 = 0x4000000,
    SoundTransparent = 0x8000000,
    Impassable = 0x10000000,
}

/// <summary>
/// One level quad. P = indices into the PNTA, T = indices into the TXCA, C = baked vertex light as 0x00RRGGBB.
/// Triangles (flag Triangle) repeat the third corner in P3/T3.
/// </summary>
public readonly record struct GunkQuad(
    int P0, int P1, int P2, int P3,
    int T0, int T1, int T2, int T3,
    uint C0, uint C1, uint C2, uint C3,
    GunkFlags Flags, int ObjectId)
{
    public int Point(int corner) => corner switch
    {
        0 => P0, 1 => P1, 2 => P2, 3 => P3,
        _ => throw new ArgumentOutOfRangeException(nameof(corner)),
    };

    public int TexCoord(int corner) => corner switch
    {
        0 => T0, 1 => T1, 2 => T2, 3 => T3,
        _ => throw new ArgumentOutOfRangeException(nameof(corner)),
    };

    public uint Color(int corner) => corner switch
    {
        0 => C0, 1 => C1, 2 => C2, 3 => C3,
        _ => throw new ArgumentOutOfRangeException(nameof(corner)),
    };
}

/// <summary>Level quads: count at 0x1C, 56-byte quads at 0x20.</summary>
public static class Agqg
{
    public static readonly Tag Id = Tag.Parse("AGQG");
    private const int QuadSize = 56;

    public static GunkQuad[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, QuadSize);
        var result = new GunkQuad[count];
        for (int i = 0; i < count; i++)
        {
            int b = 0x20 + i * QuadSize;
            result[i] = new GunkQuad(
                r.ReadInt32(b), r.ReadInt32(b + 4), r.ReadInt32(b + 8), r.ReadInt32(b + 12),
                r.ReadInt32(b + 16), r.ReadInt32(b + 20), r.ReadInt32(b + 24), r.ReadInt32(b + 28),
                r.ReadUInt32(b + 32), r.ReadUInt32(b + 36), r.ReadUInt32(b + 40), r.ReadUInt32(b + 44),
                (GunkFlags)r.ReadUInt32(b + 48), r.ReadInt32(b + 52));
        }
        return result;
    }
}
