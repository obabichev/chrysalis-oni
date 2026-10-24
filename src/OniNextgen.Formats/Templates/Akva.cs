using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>BNV flags (AKVA +0x5C, docs/formats/ai.md §5).</summary>
[Flags]
public enum BnvFlags
{
    None = 0,
    /// <summary>A straight staircase or ramp: the volume carries a stair plane and its grid is one walkable band.</summary>
    Stairs = 0x1,
    SpiralStairs = 0x2,
    /// <summary>A room: a node of the pathfinding graph (every BNV of levels 1–4 has it).</summary>
    Room = 0x4,
    /// <summary>No pathfinding in this volume.</summary>
    NonAI = 0x8,
    /// <summary>A room without a grid (walk straight inside it); level 4 has one.</summary>
    SimplePathfinding = 0x10,
}

/// <summary>
/// One BNV (navigation volume), 0x74 bytes. Grid fields: <see cref="GridX"/> × <see cref="GridZ"/> cells of
/// <see cref="CellSize"/> units, compressed at <see cref="GridOffset"/> (bytes into the level .raw, <see cref="GridSize"/>
/// bytes; 0 = no grid); cell (0, 0) starts <see cref="GridOriginX"/>/<see cref="GridOriginZ"/> cells from
/// <see cref="Min"/>. <see cref="StairPlane"/> (a, b, c, d) and <see cref="StairHeight"/> are zero unless
/// <see cref="BnvFlags.Stairs"/>.
/// </summary>
public readonly record struct BnvRecord(
    int BspRoot, int Index, int FirstSide, int EndSide, int Child, int Next,
    int GridX, int GridZ, uint GridOffset, int GridSize, float CellSize,
    Vector3 Min, Vector3 Max, short GridOriginX, short GridOriginZ, int Parent,
    BnvFlags Flags, Vector4 StairPlane, float StairHeight);

/// <summary>AKVA: BNV node array, count at 0x1C, 0x74-byte nodes at 0x20.</summary>
public static class Akva
{
    public static readonly Tag Id = Tag.Parse("AKVA");
    public const int NodeSize = 0x74;

    public static BnvRecord[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, NodeSize);
        var result = new BnvRecord[count];
        for (int i = 0; i < count; i++)
        {
            int b = 0x20 + i * NodeSize;
            uint origin = r.ReadUInt32(b + 0x48);
            result[i] = new BnvRecord(
                BspRoot: r.ReadInt32(b), Index: r.ReadInt32(b + 0x04),
                FirstSide: r.ReadInt32(b + 0x08), EndSide: r.ReadInt32(b + 0x0C),
                Child: r.ReadInt32(b + 0x10), Next: r.ReadInt32(b + 0x14),
                GridX: r.ReadInt32(b + 0x1C), GridZ: r.ReadInt32(b + 0x20),
                GridOffset: r.ReadUInt32(b + 0x24), GridSize: r.ReadInt32(b + 0x28), CellSize: r.ReadSingle(b + 0x2C),
                Min: r.ReadVector3(b + 0x30), Max: r.ReadVector3(b + 0x3C),
                GridOriginX: (short)(origin & 0xFFFF), GridOriginZ: (short)(origin >> 16),
                Parent: r.ReadInt32(b + 0x4C), Flags: (BnvFlags)r.ReadInt32(b + 0x5C),
                StairPlane: new Vector4(r.ReadVector3(b + 0x60), r.ReadSingle(b + 0x6C)),
                StairHeight: r.ReadSingle(b + 0x70));
        }
        return result;
    }
}

/// <summary>
/// One BNV side (AKBA element, 28 bytes): its PLEA plane (bit 31 = reversed) and the range
/// [<see cref="FirstAdjacency"/>, <see cref="EndAdjacency"/>) of AKAA entries leaving through it. The four ints after
/// those (ghost-quad and BNV-quad index ranges) are zero in AE and not needed for the room graph.
/// </summary>
public readonly record struct BnvSide(uint Plane, int FirstAdjacency, int EndAdjacency);

/// <summary>AKBA: BNV side array, count at 0x1C, 28-byte sides at 0x20.</summary>
public static class Akba
{
    public static readonly Tag Id = Tag.Parse("AKBA");

    public static BnvSide[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 28);
        var result = new BnvSide[count];
        for (int i = 0; i < count; i++)
        {
            int b = 0x20 + i * 28;
            result[i] = new BnvSide(r.ReadUInt32(b), r.ReadInt32(b + 4), r.ReadInt32(b + 8));
        }
        return result;
    }
}

/// <summary>One adjacency (AKAA element, 12 bytes): the BNV on the other side, the ghost quad shared with it, flags (0 in levels 1–4).</summary>
public readonly record struct BnvAdjacency(int Bnv, int Quad, int Flags);

/// <summary>AKAA: adjacency array, count at 0x1C, 12-byte entries at 0x20.</summary>
public static class Akaa
{
    public static readonly Tag Id = Tag.Parse("AKAA");

    public static BnvAdjacency[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 12);
        var result = new BnvAdjacency[count];
        for (int i = 0; i < count; i++)
        {
            int b = 0x20 + i * 12;
            result[i] = new BnvAdjacency(r.ReadInt32(b), r.ReadInt32(b + 4), r.ReadInt32(b + 8));
        }
        return result;
    }
}

/// <summary>
/// One node of a BNV's BSP (AKBP element, 12 bytes) [L]: a PLEA plane (bit 31 = reversed) and the node to test next
/// when the point is on the plane's inner side (value ≤ 0) or its outer side; −1 there ends the test: inside on the inner
/// side, outside on the outer side.
/// </summary>
public readonly record struct BnvBspNode(uint Plane, int Inner, int Outer);

/// <summary>AKBP: the BSP nodes of the BNVs, a uint16 count at 0x1E, 12-byte nodes at 0x20 (0xFFFFFFFF children read as −1).</summary>
public static class Akbp
{
    public static readonly Tag Id = Tag.Parse("AKBP");

    public static BnvBspNode[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 12);
        var result = new BnvBspNode[count];
        for (int i = 0; i < count; i++)
        {
            int b = 0x20 + i * 12;
            result[i] = new BnvBspNode(r.ReadUInt32(b), r.ReadInt32(b + 4), r.ReadInt32(b + 8));
        }
        return result;
    }
}

/// <summary>PLEA: the environment's plane equations (a, b, c, d: a x + b y + c z + d = 0), count at 0x1C, 16 bytes each at 0x20.</summary>
public static class Plea
{
    public static readonly Tag Id = Tag.Parse("PLEA");

    public static Vector4[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 16);
        var result = new Vector4[count];
        for (int i = 0; i < count; i++) result[i] = new Vector4(r.ReadVector3(0x20 + i * 16), r.ReadSingle(0x20 + i * 16 + 12));
        return result;
    }
}
