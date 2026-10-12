using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Export;

/// <summary>Writes a posed character as Wavefront OBJ + MTL with PNG textures (engine units, Oni winding).</summary>
public static class CharacterObjWriter
{
    /// <summary>Writes &lt;class&gt;.obj, &lt;class&gt;.mtl and textures/*.png to <paramref name="outDir"/>; returns the triangle count.</summary>
    public static int Write(Character character, Pose pose, string outDir)
    {
        Directory.CreateDirectory(Path.Combine(outDir, "textures"));
        string baseName = FileNames.Safe(character.ClassName);
        using var obj = new StreamWriter(Path.Combine(outDir, baseName + ".obj"));
        using var mtl = new StreamWriter(Path.Combine(outDir, baseName + ".mtl"));
        obj.WriteLine($"# {character.ClassName} ({character.Body.Name})");
        obj.WriteLine($"mtllib {baseName}.mtl");

        var world = pose.World(character.Body);
        var writtenTextures = new Dictionary<Texture, string>();
        int vertexBase = 1, triangles = 0;
        foreach (var part in character.Body.Parts)
        {
            string material = $"part{part.Index:D2}_{part.Name}";
            mtl.WriteLine($"newmtl {material}");
            if (character.Textures[part.Index] is { } texture)
            {
                if (!writtenTextures.TryGetValue(texture, out var file))
                {
                    file = $"textures/{writtenTextures.Count:D2}_{FileNames.Safe(texture.Name ?? material)}.png";
                    using (var png = File.Create(Path.Combine(outDir, file)))
                        PngWriter.Write(png, texture.Width, texture.Height, texture.Rgba);
                    writtenTextures[texture] = file;
                }
                mtl.WriteLine($"map_Kd {file}");
            }

            var mesh = part.Mesh;
            var transform = world[part.Index];
            obj.WriteLine($"o {part.Name}");
            obj.WriteLine($"usemtl {material}");
            foreach (var p in mesh.Positions)
            {
                var v = OniSpace.ToEngine(transform.Apply(p) * character.BodyScale);
                obj.WriteLine(FormattableString.Invariant($"v {v.X} {v.Y} {v.Z}"));
            }
            foreach (var t in mesh.Uvs)
            {
                var uv = OniSpace.ToEngineUv(t);
                obj.WriteLine(FormattableString.Invariant($"vt {uv.X} {1 - uv.Y}"));
            }
            foreach (var n in mesh.Normals)
            {
                var d = OniSpace.ToEngineDirection(Vector3.Transform(n, transform.Rotation));
                obj.WriteLine(FormattableString.Invariant($"vn {d.X} {d.Y} {d.Z}"));
            }
            for (int i = 0; i < mesh.Triangles.Length; i += 3)
            {
                int a = mesh.Triangles[i] + vertexBase, b = mesh.Triangles[i + 1] + vertexBase, c = mesh.Triangles[i + 2] + vertexBase;
                // OBJ front faces are counter-clockwise like Oni's; mirroring would reverse them.
                if (OniSpace.MirrorZ) (b, c) = (c, b);
                obj.WriteLine($"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}");
            }
            vertexBase += mesh.Positions.Length;
            triangles += mesh.TriangleCount;
        }
        return triangles;
    }
}
