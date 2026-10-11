using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Export;
using OniNextgen.Formats.Tests.Support;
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
        Assert.Contains("f 1/1 2/2 3/3", obj);
        var mtl = File.ReadAllLines(Path.Combine(dir.Path, "level7.mtl"));
        Assert.Contains("newmtl tex0", mtl);
        Assert.Contains("map_Kd textures/TXMP_wall.png", mtl);
        Assert.True(File.Exists(Path.Combine(dir.Path, "textures", "TXMP_wall.png")));
    }
}
