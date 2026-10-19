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

    /// <summary>The static body characters collide with (spec M3 §3.2); its shape holds the level's collision triangles.</summary>
    public required StaticBody3D Collision { get; init; }
    public required LevelCollision CollisionSource { get; init; }

    /// <summary>The static body shots collide with (<see cref="LevelBuilder.ShotLayer"/>) and its triangles' textures.</summary>
    public required StaticBody3D ShotCollision { get; init; }
    public required ShotCollision ShotSource { get; init; }

    private MeshInstance3D? _collisionView;

    public bool CollisionVisible => _collisionView?.Visible == true;

    /// <summary>The F9 view: every colliding triangle's edges in green, built on first use.</summary>
    public void SetCollisionVisible(bool visible)
    {
        if (visible && _collisionView is null)
        {
            _collisionView = LevelBuilder.CollisionView(CollisionSource);
            Root.AddChild(_collisionView);
        }
        if (_collisionView is not null) _collisionView.Visible = visible;
    }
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

        var collision = CollisionBody(level.Collision);
        root.AddChild(collision);
        var shots = TriangleBody("ShotCollision", ShotLayer, level.ShotCollision.Faces);
        root.AddChild(shots);
        return new BuiltLevel
        {
            Root = root, Bounds = bounds ?? new Aabb(), Slots = slots, Collision = collision, CollisionSource = level.Collision,
            ShotCollision = shots, ShotSource = level.ShotCollision,
        };
    }

    /// <summary>Physics layer of level geometry; characters collide with it.</summary>
    public const uint LevelLayer = 1;

    /// <summary>
    /// Physics layer of the shot geometry (R-ShotGeometry): only <see cref="GodotCollisionWorld.Cast"/> queries it, so it
    /// never blocks characters or the camera.
    /// </summary>
    public const uint ShotLayer = 4;

    /// <summary>
    /// One static body with one concave shape of all colliding triangles. Back faces collide: blocker boxes are two-sided
    /// and one-sided shells must not be passable from behind (docs/formats/collision.md §4).
    /// </summary>
    public static StaticBody3D CollisionBody(LevelCollision collision) => TriangleBody("Collision", LevelLayer, collision.Faces);

    /// <summary>
    /// A static body on <paramref name="layer"/> with one two-sided concave shape of <paramref name="triangles"/> (engine
    /// space, three corners each); a ray's face index is the triangle's index.
    /// </summary>
    private static StaticBody3D TriangleBody(string name, uint layer, System.Numerics.Vector3[] triangles)
    {
        var body = new StaticBody3D { Name = name, CollisionLayer = layer, CollisionMask = 0 };
        if (triangles.Length < 3) return body;
        var faces = new Vector3[triangles.Length];
        for (int i = 0; i < faces.Length; i++) faces[i] = new Vector3(triangles[i].X, triangles[i].Y, triangles[i].Z);
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces);
        body.AddChild(new CollisionShape3D { Shape = shape, Name = "Triangles" });
        return body;
    }

    /// <summary>The collision triangles' edges as green lines (unshaded; invisible blockers show as outlines).</summary>
    public static MeshInstance3D CollisionView(LevelCollision collision)
    {
        var lines = new Vector3[collision.Faces.Length * 2];
        for (int t = 0; t < collision.Faces.Length; t += 3)
        for (int e = 0; e < 3; e++)
        {
            var a = collision.Faces[t + e];
            var b = collision.Faces[t + (e + 1) % 3];
            lines[(t + e) * 2] = new Vector3(a.X, a.Y, a.Z);
            lines[(t + e) * 2 + 1] = new Vector3(b.X, b.Y, b.Z);
        }
        var mesh = new ArrayMesh();
        if (lines.Length > 0)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = lines;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
            mesh.SurfaceSetMaterial(0, new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.2f, 1f, 0.3f),
            });
        }
        return new MeshInstance3D { Mesh = mesh, Name = "CollisionView", Visible = false };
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

    public static ImageTexture Checkerboard()
    {
        var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
            image.SetPixel(x, y, (x / 8 + y / 8) % 2 == 0 ? new Color(1, 0, 1) : new Color(0, 0, 0));
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
