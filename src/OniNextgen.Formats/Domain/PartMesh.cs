using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// One body part's mesh in the part's own frame: raw Oni units, Oni winding (counter-clockwise front faces).
/// Vertex k is Positions[k], Normals[k] and Uvs[k]; Triangles holds three vertex indices per triangle.
/// </summary>
public sealed record PartMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, int[] Triangles)
{
    public int TriangleCount => Triangles.Length / 3;

    /// <summary>The same mesh in engine space (<see cref="OniSpace"/>): scaled, engine winding, engine UVs.</summary>
    public EngineMesh ToEngine()
    {
        var indices = (int[])Triangles.Clone();
        if (OniSpace.ReverseWinding)
            for (int i = 0; i < indices.Length; i += 3)
                (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        return new EngineMesh(
            Positions.Select(OniSpace.ToEngine).ToArray(),
            Normals.Select(OniSpace.ToEngineDirection).ToArray(),
            Uvs.Select(OniSpace.ToEngineUv).ToArray(),
            indices);
    }
}

/// <summary>A mesh ready for the engine: engine-space positions and normals, engine UVs, engine winding.</summary>
public sealed record EngineMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, int[] Indices);

/// <summary>Turns M3GM arrays into a triangle list (docs/formats/bodies.md, "Triangle strips").</summary>
public static class PartMeshBuilder
{
    /// <summary>Bit 31 of a strip entry starts a new strip; the low 31 bits are the vertex index.</summary>
    public const uint StripStart = 0x80000000;

    public static PartMesh Build(Vector3[] positions, Vector3[] normals, Vector2[] uvs, uint[] strips,
        Vector3[] faceNormals, uint[] faceNormalIndices, string context)
    {
        if (normals.Length != positions.Length || uvs.Length != positions.Length)
            throw new OniFormatException(context,
                $"{positions.Length} points but {normals.Length} vertex normals and {uvs.Length} texture coordinates");

        var triangles = new List<int>(strips.Length * 3);
        int stripBegin = 0;
        for (int i = 0; i < strips.Length; i++)
        {
            uint entry = strips[i];
            int vertex = (int)(entry & ~StripStart);
            if (vertex >= positions.Length)
                throw new OniFormatException(context, $"strip entry {i}: vertex {vertex} out of range ({positions.Length} vertices)");
            if ((entry & StripStart) != 0)
            {
                if (i > 0 && i - stripBegin < 3)
                    throw new OniFormatException(context, $"strip at entry {stripBegin} has fewer than 3 vertices");
                stripBegin = i;
            }
            else if (i == 0)
            {
                throw new OniFormatException(context, "the first strip entry does not start a strip (bit 31 clear)");
            }

            int k = i - stripBegin;
            if (k < 2) continue;
            int a = (int)(strips[i - 2] & ~StripStart), b = (int)(strips[i - 1] & ~StripStart);
            if (k % 2 == 0) triangles.AddRange(new[] { a, b, vertex });
            else triangles.AddRange(new[] { b, a, vertex });
        }
        if (strips.Length > 0 && strips.Length - stripBegin < 3)
            throw new OniFormatException(context, $"strip at entry {stripBegin} has fewer than 3 vertices");

        int count = triangles.Count / 3;
        if (faceNormalIndices.Length != count)
            throw new OniFormatException(context, $"{count} triangles but {faceNormalIndices.Length} face normal indices");
        for (int t = 0; t < count; t++)
        {
            uint n = faceNormalIndices[t];
            if (n >= faceNormals.Length)
                throw new OniFormatException(context, $"triangle {t}: face normal {n} out of range ({faceNormals.Length})");
            Vector3 p0 = positions[triangles[3 * t]], p1 = positions[triangles[3 * t + 1]], p2 = positions[triangles[3 * t + 2]];
            // Some parts are stored with the opposite winding; the stored face normal says which side is the front.
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), faceNormals[n]) < 0)
                (triangles[3 * t + 1], triangles[3 * t + 2]) = (triangles[3 * t + 2], triangles[3 * t + 1]);
        }
        return new PartMesh(positions, normals, uvs, triangles.ToArray());
    }
}

public static class PartMeshLoader
{
    public static PartMesh Load(LevelFiles files, InstanceRef geometry)
    {
        var m = M3gm.Read(geometry);
        string context = $"{geometry.File.FileName} #{geometry.Index} {geometry.Tag}";
        return PartMeshBuilder.Build(
            Pnta.Read(Required.Link(files, geometry, m.Points, "points (PNTA)")),
            Vcra.Read(Required.Link(files, geometry, m.VertexNormals, "vertex normals (VCRA)")),
            Txca.Read(Required.Link(files, geometry, m.TexCoords, "texture coordinates (TXCA)")),
            Idxa.Read(Required.Link(files, geometry, m.TriangleStrips, "triangle strips (IDXA)")),
            Vcra.Read(Required.Link(files, geometry, m.FaceNormals, "face normals (VCRA)")),
            Idxa.Read(Required.Link(files, geometry, m.FaceNormalIndices, "face normal indices (IDXA)")),
            context);
    }
}
