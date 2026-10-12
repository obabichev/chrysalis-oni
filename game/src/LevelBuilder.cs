using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Textures;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>One material per surface group. Texture is what Normal mode shows (a checkerboard when Missing).</summary>
public sealed record MaterialSlot(StandardMaterial3D Material, Texture2D Texture, bool Missing);

public sealed class BuiltLevel
{
    public required Node3D Root { get; init; }
    public required Aabb Bounds { get; init; }
    public required IReadOnlyList<MaterialSlot> Slots { get; init; }
}

/// <summary>Turns a decoded level into Godot meshes and unshaded materials showing texture × baked vertex light.</summary>
public static class LevelBuilder
{
    /// <summary>Multiplier for Oni's baked vertex light. 1: the light values already span the full range (see docs/formats/environment.md).</summary>
    public const float VertexLightScale = 1f;

    private const int SurfacesPerMesh = 200; // Godot allows at most 256 surfaces per mesh

    public static BuiltLevel Build(Level level)
    {
        var root = new Node3D { Name = $"Level{level.Number}" };
        var textures = new Dictionary<int, ImageTexture>();
        var checker = Checkerboard();
        var slots = new List<MaterialSlot>();
        Aabb? bounds = null;
        ArrayMesh? mesh = null;

        foreach (var group in level.Geometry.Groups)
        {
            if (mesh is null || mesh.GetSurfaceCount() >= SurfacesPerMesh)
            {
                mesh = new ArrayMesh();
                root.AddChild(new MeshInstance3D { Mesh = mesh, Name = $"Environment{root.GetChildCount()}" });
            }

            var vertices = new Vector3[group.Positions.Length];
            var uvs = new Vector2[group.Positions.Length];
            var colors = new Color[group.Positions.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = group.Positions[i];
                vertices[i] = new Vector3(p.X, p.Y, p.Z);
                uvs[i] = new Vector2(group.Uvs[i].X, group.Uvs[i].Y);
                colors[i] = Color.Color8(group.Colors[i * 4], group.Colors[i * 4 + 1], group.Colors[i * 4 + 2], group.Colors[i * 4 + 3]);
                bounds = bounds is { } b ? b.Expand(vertices[i]) : new Aabb(vertices[i], Vector3.Zero);
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Color] = colors;
            arrays[(int)Mesh.ArrayType.Index] = group.Indices;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            var source = level.TextureFor(group.Material.TextureIndex);
            Texture2D albedo = source is null ? checker : GetTexture(textures, group.Material.TextureIndex, source);
            var material = CreateMaterial(group.Material, source, albedo);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            slots.Add(new MaterialSlot(material, albedo, source is null));
        }

        return new BuiltLevel { Root = root, Bounds = bounds ?? new Aabb(), Slots = slots };
    }

    private static ImageTexture GetTexture(Dictionary<int, ImageTexture> cache, int index, OniTexture source)
    {
        if (cache.TryGetValue(index, out var existing)) return existing;
        var image = Image.CreateFromData(source.Width, source.Height, false, Image.Format.Rgba8, source.Rgba);
        image.GenerateMipmaps();
        return cache[index] = ImageTexture.CreateFromImage(image);
    }

    private static StandardMaterial3D CreateMaterial(MaterialKey key, OniTexture? source, Texture2D albedo)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            AlbedoTexture = albedo,
            AlbedoColor = new Color(VertexLightScale, VertexLightScale, VertexLightScale),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            CullMode = key.TwoSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
            TextureRepeat = Repeats(source),
        };

        bool additive = source is not null && (source.Flags & TextureFlags.AdditiveBlend) != 0;
        if (additive)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
        }
        else if (key.Transparent)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }
        else if (source?.AlphaIsOpacity == true)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = 0.5f;
        }
        return material;
    }

    /// <summary>
    /// TXMP wrap flags (docs/formats/textures.md). StandardMaterial3D can only repeat or clamp both axes together, so a
    /// texture clamps only when both DisableUWrap and DisableVWrap are set. Single-axis clamping (under 100 textures,
    /// all in level geometry) keeps repeating; exact per-axis wrap needs a custom shader (milestone 7).
    /// </summary>
    public static bool Repeats(OniTexture? source) => source is null || source.RepeatU || source.RepeatV;

    private static ImageTexture Checkerboard()
    {
        var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
            image.SetPixel(x, y, (x / 8 + y / 8) % 2 == 0 ? new Color(1, 0, 1) : new Color(0, 0, 0));
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
