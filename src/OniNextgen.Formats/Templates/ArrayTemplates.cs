using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Point array: bounding box and sphere (unused), count at 0x3C, Vector3 elements at 0x40.</summary>
public static class Pnta
{
    public static readonly Tag Id = Tag.Parse("PNTA");

    public static Vector3[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x3C, 0x40, 12);
        var result = new Vector3[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector3(0x40 + i * 12);
        return result;
    }
}

/// <summary>Texture coordinate array: count at 0x1C, Vector2 elements at 0x20.</summary>
public static class Txca
{
    public static readonly Tag Id = Tag.Parse("TXCA");

    public static Vector2[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 8);
        var result = new Vector2[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector2(0x20 + i * 8);
        return result;
    }
}

/// <summary>Texture list: count at 0x1C, raw links to TXMP at 0x20.</summary>
public static class Txma
{
    public static readonly Tag Id = Tag.Parse("TXMA");

    public static int[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadInt32(0x20 + i * 4);
        return result;
    }
}

/// <summary>Per-quad render info: count at 0x1C, 4-byte elements at 0x20; low 16 bits = index into the level's TXMA.</summary>
public static class Agqr
{
    public static readonly Tag Id = Tag.Parse("AGQR");

    public static ushort[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var result = new ushort[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadUInt16(0x20 + i * 4);
        return result;
    }
}
