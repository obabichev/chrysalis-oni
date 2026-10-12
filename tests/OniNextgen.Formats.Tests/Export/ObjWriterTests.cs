using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Export;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Export;

public class ObjWriterTests
{
    [Fact]
    public void Writes_vertices_uvs_faces_materials_and_textures()
    {
        using var dir = new TempDir();
        var group = new SurfaceGroup(new MaterialKey(0, false, false),
            new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) },
            new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1) },
            new byte[12], new[] { 0, 1, 2 });
        var level = new Level
        {
            Number = 7,
            Name = "EnvTest",
            Geometry = new LevelGeometry(new[] { group }, 0),
            Textures = new Texture?[] { new("TXMP/wall", 1, 1, new byte[] { 1, 2, 3, 255 }, TextureFlags.None, false) },
            TextureNames = new string?[] { "TXMP/wall" },
            Issues = Array.Empty<LoadIssue>(),
            UnresolvedPlaceholders = Array.Empty<string>(),
        };

        ObjWriter.Write(level, dir.Path);

        var obj = File.ReadAllLines(Path.Combine(dir.Path, "level7.obj"));
        Assert.Contains("mtllib level7.mtl", obj);
        Assert.Contains("usemtl tex0", obj);
        Assert.Contains("v 1 0 0", obj);
        Assert.Contains("vt 0 1", obj);          // OBJ's v axis points up: v' = 1 - v
        // Indices carry the engine winding; the OBJ restores Oni's counter-clockwise order.
        Assert.Contains(OniSpace.ReverseWinding ? "f 1/1 3/3 2/2" : "f 1/1 2/2 3/3", obj);
        var mtl = File.ReadAllLines(Path.Combine(dir.Path, "level7.mtl"));
        Assert.Contains("newmtl tex0", mtl);
        Assert.Contains("map_Kd textures/000_TXMP_wall.png", mtl);
        Assert.True(File.Exists(Path.Combine(dir.Path, "textures", "000_TXMP_wall.png")));
    }

    [Fact]
    public void Builder_produced_quad_is_exported_in_Oni_corner_order()
    {
        Vector3[] points = { new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), new(0, 10, 0) };
        Vector2[] uvs = { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
        var quad = new GunkQuad(0, 1, 2, 3, 0, 1, 2, 3, 0, 0, 0, 0, GunkFlags.None, -1);
        var geometry = LevelGeometryBuilder.Build(new EnvironmentData(points, uvs, new[] { quad }, new ushort[] { 0 }), "test");
        using var dir = new TempDir();
        var level = new Level
        {
            Number = 1, Name = "Q", Geometry = geometry, Textures = new Texture?[1], TextureNames = new string?[1],
            Issues = Array.Empty<LoadIssue>(), UnresolvedPlaceholders = Array.Empty<string>(),
        };

        ObjWriter.Write(level, dir.Path);

        var lines = File.ReadAllLines(Path.Combine(dir.Path, "level1.obj"));
        var v = lines.Where(l => l.StartsWith("v ")).ToArray();
        Assert.Equal(4, v.Length);   // corners in Oni order
        var faces = lines.Where(l => l.StartsWith("f ")).Select(l => l[2..].Split(' ').Select(x => int.Parse(x.Split('/')[0])).ToArray()).ToArray();
        Assert.Equal(new[] { 1, 2, 3 }, faces[0]);
        Assert.Equal(new[] { 1, 3, 4 }, faces[1]);
    }
}
