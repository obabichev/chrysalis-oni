using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Export;

/// <summary>Writes a level as Wavefront OBJ + MTL with PNG textures, for inspection in Blender and similar tools.</summary>
public static class ObjWriter
{
    public static void Write(Level level, string outDir)
    {
        Directory.CreateDirectory(Path.Combine(outDir, "textures"));
        string baseName = $"level{level.Number}";
        using var obj = new StreamWriter(Path.Combine(outDir, baseName + ".obj"));
        using var mtl = new StreamWriter(Path.Combine(outDir, baseName + ".mtl"));
        obj.WriteLine($"# {level.Name}");
        obj.WriteLine($"mtllib {baseName}.mtl");

        var written = new HashSet<int>();
        int vertexBase = 1;
        foreach (var group in level.Geometry.Groups)
        {
            string material = $"tex{group.Material.TextureIndex}";
            if (written.Add(group.Material.TextureIndex))
            {
                mtl.WriteLine($"newmtl {material}");
                if (level.TextureFor(group.Material.TextureIndex) is { } texture)
                {
                    string file = $"textures/{group.Material.TextureIndex:D3}_{FileNames.Safe(texture.Name ?? material)}.png";
                    using (var png = File.Create(Path.Combine(outDir, file)))
                        PngWriter.Write(png, texture.Width, texture.Height, texture.Rgba);
                    mtl.WriteLine($"map_Kd {file}");
                }
            }

            obj.WriteLine($"usemtl {material}");
            foreach (var p in group.Positions) obj.WriteLine(FormattableString.Invariant($"v {p.X} {p.Y} {p.Z}"));
            foreach (var t in group.Uvs) obj.WriteLine(FormattableString.Invariant($"vt {t.X} {1 - t.Y}"));
            for (int i = 0; i < group.Indices.Length; i += 3)
            {
                int a = group.Indices[i] + vertexBase, b = group.Indices[i + 1] + vertexBase, c = group.Indices[i + 2] + vertexBase;
                // Indices carry the engine winding; write Oni's original counter-clockwise order.
                if (OniSpace.ReverseWinding) (b, c) = (c, b);
                obj.WriteLine($"f {a}/{a} {b}/{b} {c}/{c}");
            }
            vertexBase += group.Positions.Length;
        }
    }
}
