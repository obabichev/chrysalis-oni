using System.Numerics;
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

    /// <summary>Parent of each part in the standard 19-part hierarchy (docs/formats/bodies.md); -1 for the pelvis.</summary>
    public static readonly int[] StandardParents = { -1, 0, 1, 2, 0, 4, 5, 0, 7, 8, 9, 9, 11, 12, 13, 9, 15, 16, 17 };

    /// <summary>Rest offsets of the synthetic body: hips at Z ±1, every other part 2 units along its parent's +X.</summary>
    public static readonly Vector3[] StandardOffsets = Enumerable.Range(0, 19).Select(i => i switch
    {
        0 => Vector3.Zero,
        1 => new Vector3(0, 0, 1),
        4 => new Vector3(0, 0, -1),
        _ => new Vector3(2, 0, 0),
    }).ToArray();

    /// <summary>
    /// A TRBS whose slot 4 is a complete body (TRCM → TRGA with 19 meshes of length 1, TRTA <see cref="StandardOffsets"/>,
    /// TRIA built from <see cref="StandardParents"/> as child/sibling links with a junk parent byte). Slots 0–3 point at a
    /// TRCM with null links, so loading any other slot fails.
    /// </summary>
    public static int AddBody(DatFileBuilder b, string name)
    {
        var meshes = Enumerable.Range(0, 19).Select(_ => AddPartMesh(b, 1)).ToArray();
        var trga = new PayloadWriter().At(0x1E).UInt16(19);
        foreach (int m in meshes) trga.Int32(Link.Encode(m));
        int geometries = b.Add("TRGA", null, trga.ToArray());

        var trta = new PayloadWriter().At(0x1E).UInt16(19);
        foreach (var o in StandardOffsets) trta.Vector3(o.X, o.Y, o.Z);
        int translations = b.Add("TRTA", null, trta.ToArray());
        int hierarchy = b.Add("TRIA", null, TriaPayload(StandardParents));

        int decoy = b.Add("TRCM", null, TrcmPayload(0, 0, 0));
        int body = b.Add("TRCM", null, TrcmPayload(geometries, translations, hierarchy));
        return b.Add("TRBS", name, new PayloadWriter().At(0x08)
            .Int32(Link.Encode(decoy)).Int32(Link.Encode(decoy)).Int32(Link.Encode(decoy)).Int32(Link.Encode(decoy))
            .Int32(Link.Encode(body)).At(0x20).ToArray());
    }

    /// <summary>TRIA elements (parent byte, first child, next sibling, unused) derived from a parent table; the parent byte is written as 0xDE.</summary>
    public static byte[] TriaPayload(int[] parents)
    {
        var firstChild = new byte[parents.Length];
        var sibling = new byte[parents.Length];
        for (int c = parents.Length - 1; c >= 1; c--)
        {
            int p = parents[c];
            sibling[c] = firstChild[p];
            firstChild[p] = (byte)c;
        }
        var w = new PayloadWriter().At(0x1E).UInt16((ushort)parents.Length);
        for (int i = 0; i < parents.Length; i++) w.Byte(0xDE).Byte(firstChild[i]).Byte(sibling[i]).Byte(0);
        return w.ToArray();
    }

    private static byte[] TrcmPayload(int geometries, int translations, int hierarchy) =>
        new PayloadWriter().At(0x0C).UInt16(19).At(0x5C)
            .Int32(geometries == 0 ? 0 : Link.Encode(geometries))
            .Int32(translations == 0 ? 0 : Link.Encode(translations))
            .Int32(hierarchy == 0 ? 0 : Link.Encode(hierarchy)).At(0x80).ToArray();
}
