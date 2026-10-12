using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Adds synthetic character data to a <see cref="DatFileBuilder"/>. Each method returns the index of the instance it adds last.</summary>
public static class CharacterPayloads
{
    /// <summary>
    /// A flat rectangle along +X from 0 to <paramref name="length"/> (Y from -0.5 to 0.5, Z = 0), facing +Z:
    /// PNTA, VCRA (vertex normals), VCRA (face normals), TXCA, IDXA (one strip 0 1 2 3), IDXA (face normal per
    /// triangle), then the M3GM. Decodes to triangles (0,1,2) and (2,1,3).
    /// </summary>
    public static int AddPartMesh(DatFileBuilder b, float length)
    {
        int points = b.Add("PNTA", null, new PayloadWriter().At(0x3C).Int32(4)
            .Vector3(0, -0.5f, 0).Vector3(length, -0.5f, 0).Vector3(0, 0.5f, 0).Vector3(length, 0.5f, 0).ToArray());
        int vertexNormals = b.Add("VCRA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector3(0, 0, 1).Vector3(0, 0, 1).Vector3(0, 0, 1).Vector3(0, 0, 1).ToArray());
        int faceNormals = b.Add("VCRA", null, new PayloadWriter().At(0x1C).Int32(1).Vector3(0, 0, 1).ToArray());
        int texCoords = b.Add("TXCA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector2(0, 0).Vector2(1, 0).Vector2(0, 1).Vector2(1, 1).ToArray());
        int strips = b.Add("IDXA", null, new PayloadWriter().At(0x1C).Int32(4)
            .UInt32(0x80000000).UInt32(1).UInt32(2).UInt32(3).ToArray());
        int faceIndices = b.Add("IDXA", null, new PayloadWriter().At(0x1C).Int32(2).UInt32(0).UInt32(0).ToArray());
        return b.Add("M3GM", null, new PayloadWriter().At(0x08).UInt32(0)
            .Int32(Link.Encode(points)).Int32(Link.Encode(vertexNormals)).Int32(Link.Encode(faceNormals))
            .Int32(Link.Encode(texCoords)).Int32(Link.Encode(strips)).Int32(Link.Encode(faceIndices))
            .Int32(0).Int32(0).At(0x40).ToArray());
    }
}
