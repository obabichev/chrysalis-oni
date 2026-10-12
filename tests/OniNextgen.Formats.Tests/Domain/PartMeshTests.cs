using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class PartMeshTests
{
    // A unit square in the XY plane: 0 (0,0) 1 (1,0) 2 (0,1) 3 (1,1). Every triangle below faces +Z.
    private static readonly Vector3[] Square = { new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(1, 1, 0) };
    private static readonly Vector3[] SquareNormals = Enumerable.Repeat(Vector3.UnitZ, 4).ToArray();
    private static readonly Vector2[] SquareUvs = { new(0, 0), new(1, 0), new(0, 1), new(1, 1) };
    private const uint S = PartMeshBuilder.StripStart;

    private static PartMesh Build(uint[] strips, Vector3[]? faceNormals = null, uint[]? faceIndices = null,
        Vector3[]? normals = null) =>
        PartMeshBuilder.Build(Square, normals ?? SquareNormals, SquareUvs, strips,
            faceNormals ?? new[] { Vector3.UnitZ }, faceIndices ?? new uint[] { 0, 0 }, "t.dat #9 M3GM");

    [Fact]
    public void One_strip_alternates_its_winding()
    {
        var mesh = Build(new uint[] { S | 0, 1, 2, 3 });
        Assert.Equal(new[] { 0, 1, 2, 2, 1, 3 }, mesh.Triangles);
        Assert.Equal(2, mesh.TriangleCount);
    }

    [Fact]
    public void Bit_31_starts_a_new_strip()
    {
        var mesh = Build(new uint[] { S | 0, 1, 2, S | 1, 3, 2 });
        Assert.Equal(new[] { 0, 1, 2, 1, 3, 2 }, mesh.Triangles);
    }

    [Fact]
    public void A_triangle_whose_face_normal_points_the_other_way_is_flipped()
    {
        var mesh = Build(new uint[] { S | 0, 1, 2, 3 }, new[] { Vector3.UnitZ, -Vector3.UnitZ }, new uint[] { 0, 1 });
        Assert.Equal(new[] { 0, 1, 2, 2, 3, 1 }, mesh.Triangles);
    }

    [Theory]
    [InlineData(new uint[] { 0x80000000, 1, 9 }, "vertex 9 out of range")]
    [InlineData(new uint[] { 0, 1, 2 }, "does not start a strip")]
    [InlineData(new uint[] { 0x80000000, 1, 0x80000002, 3, 1 }, "strip at entry 0 has fewer than 3 vertices")]
    [InlineData(new uint[] { 0x80000000, 1, 2, 0x80000003, 1 }, "strip at entry 3 has fewer than 3 vertices")]
    public void Malformed_strips_are_format_errors_with_context(uint[] strips, string message)
    {
        var ex = Assert.Throws<OniFormatException>(() => Build(strips, faceIndices: new uint[] { 0 }));
        Assert.StartsWith("t.dat #9 M3GM:", ex.Message);
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public void Face_normal_count_must_match_the_triangles()
    {
        var ex = Assert.Throws<OniFormatException>(() => Build(new uint[] { S | 0, 1, 2, 3 }, faceIndices: new uint[] { 0 }));
        Assert.Contains("2 triangles but 1 face normal indices", ex.Message);
        ex = Assert.Throws<OniFormatException>(() => Build(new uint[] { S | 0, 1, 2 }, faceIndices: new uint[] { 4 }));
        Assert.Contains("face normal 4 out of range", ex.Message);
    }

    [Fact]
    public void Vertex_arrays_must_have_the_same_length()
    {
        var ex = Assert.Throws<OniFormatException>(() => Build(new uint[] { S | 0, 1, 2 }, faceIndices: new uint[] { 0 },
            normals: new[] { Vector3.UnitZ }));
        Assert.Contains("4 points but 1 vertex normals", ex.Message);
    }

    [Fact]
    public void ToEngine_converts_like_level_geometry()
    {
        var mesh = new PartMesh(new[] { new Vector3(10, 20, 30), new Vector3(0, 0, 0), new Vector3(1, 0, 0) },
            new[] { Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ },
            new[] { new Vector2(0.25f, 0.75f), Vector2.Zero, Vector2.One }, new[] { 0, 1, 2 });

        var engine = mesh.ToEngine();

        Assert.Equal(OniSpace.ToEngine(new Vector3(10, 20, 30)), engine.Positions[0]);
        Assert.Equal(OniSpace.ToEngineDirection(Vector3.UnitZ), engine.Normals[0]);
        Assert.Equal(OniSpace.ToEngineUv(new Vector2(0.25f, 0.75f)), engine.Uvs[0]);
        Assert.Equal(OniSpace.ReverseWinding ? new[] { 0, 2, 1 } : new[] { 0, 1, 2 }, engine.Indices);
    }

    [Fact]
    public void Rotations_and_directions_follow_the_mirror_setting()
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 2, 3)), 0.7f);
        var d = new Vector3(0.6f, 0, -0.8f);
        // Mirroring Z would turn a rotation (x, y, z, w) into (-x, -y, z, w); Oni data is not mirrored (OniSpace.MirrorZ).
        Assert.Equal(OniSpace.MirrorZ ? new Quaternion(-q.X, -q.Y, q.Z, q.W) : q, OniSpace.ToEngine(q));
        Assert.Equal(OniSpace.MirrorZ ? new Vector3(0.6f, 0, 0.8f) : d, OniSpace.ToEngineDirection(d));
    }

    [Fact]
    public void Loader_follows_the_M3GM_links()
    {
        var b = new DatFileBuilder();
        int m3gm = CharacterPayloads.AddPartMesh(b, 3);
        var file = InstanceFile.Parse("t.dat", b.Build());

        var mesh = PartMeshLoader.Load(new LevelFiles(file, file), new InstanceRef(file, m3gm));

        Assert.Equal(new Vector3(3, 0.5f, 0), mesh.Positions[3]);
        Assert.Equal(new Vector2(1, 1), mesh.Uvs[3]);
        Assert.Equal(new[] { 0, 1, 2, 2, 1, 3 }, mesh.Triangles);
    }

    [Fact]
    public void Loader_reports_a_missing_array_link()
    {
        var b = new DatFileBuilder();
        b.Add("M3GM", null, new PayloadWriter().At(0x40).ToArray());
        var file = InstanceFile.Parse("t.dat", b.Build());
        var ex = Assert.Throws<OniFormatException>(() => PartMeshLoader.Load(new LevelFiles(file, file), new InstanceRef(file, 0)));
        Assert.Equal("t.dat #0 M3GM: points (PNTA) link is missing or unresolved", ex.Message);
    }
}
