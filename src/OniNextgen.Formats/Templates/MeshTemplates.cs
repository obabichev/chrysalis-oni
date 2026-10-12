using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Vector array (unit normals): count at 0x1C, Vector3 elements at 0x20.</summary>
public static class Vcra
{
    public static readonly Tag Id = Tag.Parse("VCRA");

    public static Vector3[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 12);
        var result = new Vector3[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector3(0x20 + i * 12);
        return result;
    }
}

/// <summary>Index array: count at 0x1C, uint32 elements at 0x20 (triangle strips keep a start flag in bit 31).</summary>
public static class Idxa
{
    public static readonly Tag Id = Tag.Parse("IDXA");

    public static uint[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var result = new uint[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadUInt32(0x20 + i * 4);
        return result;
    }
}

/// <summary>Raw links of one M3GM geometry (resolve them through LevelFiles).</summary>
public sealed record M3gmRecord(
    int Points, int VertexNormals, int FaceNormals, int TexCoords, int TriangleStrips, int FaceNormalIndices, int Texture);

/// <summary>Geometry: PNTA, VCRA (vertex normals), VCRA (face normals), TXCA, IDXA (strips), IDXA (face normal per triangle), TXMP.</summary>
public static class M3gm
{
    public static readonly Tag Id = Tag.Parse("M3GM");

    public static M3gmRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new M3gmRecord(
            Points: r.ReadInt32(0x0C),
            VertexNormals: r.ReadInt32(0x10),
            FaceNormals: r.ReadInt32(0x14),
            TexCoords: r.ReadInt32(0x18),
            TriangleStrips: r.ReadInt32(0x1C),
            FaceNormalIndices: r.ReadInt32(0x20),
            Texture: r.ReadInt32(0x24));
    }
}
