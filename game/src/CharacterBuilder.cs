using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniTexture = OniNextgen.Formats.Domain.Texture;
using OniQuaternion = System.Numerics.Quaternion;
using OniVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// Godot resources of one character class, shared by every instance: a mesh per body part and two material sets
/// (normal, and dimmed for characters that are not present at level start).
/// </summary>
public sealed class CharacterAssets
{
    public required Character Character { get; init; }
    public required ArrayMesh[] Meshes { get; init; }
    public required StandardMaterial3D[] Materials { get; init; }
    public required StandardMaterial3D[] DimmedMaterials { get; init; }

    /// <summary>The class's blob shadow texture (FighterShadow), null without one.</summary>
    public Texture2D? ShadowTexture { get; init; }

    /// <summary>Unshaded (textures as authored) or simple per-pixel lighting to judge the shape.</summary>
    public void SetLit(bool lit)
    {
        var mode = lit ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded;
        foreach (var m in Materials) m.ShadingMode = mode;
        foreach (var m in DimmedMaterials) m.ShadingMode = mode;
    }
}

/// <summary>
/// One character in the scene. <see cref="Root"/> is the character frame (placed and turned in the world, unscaled);
/// below it a node scaled by the body size holds the 19 part nodes, nested like the body hierarchy.
/// </summary>
public sealed class BuiltCharacter
{
    public required CharacterAssets Assets { get; init; }
    public required Node3D Root { get; init; }
    public required Node3D[] Parts { get; init; }
    public required MeshInstance3D[] Instances { get; init; }
    public Label3D? Label { get; set; }

    public Character Character => Assets.Character;

    /// <summary>Writes a pose to the part nodes: each part's local transform is Translate(offset) · Rotate(q), in engine space.</summary>
    /// <param name="headScale">R-BigHead: the head part (a leaf of the body) drawn this many times its size, about its own origin [L].</param>
    public void Apply(Pose pose, float headScale = 1)
    {
        var parts = Character.Body.Parts;
        for (int i = 0; i < parts.Count; i++)
        {
            var offset = i == 0 ? pose.Root + parts[0].Offset : parts[i].Offset;
            var basis = new Basis(ToGodot(OniSpace.ToEngine(pose.Rotations[i])));
            if (i == (int)Bone.Head && headScale != 1 && parts.Count > (int)Bone.RightFist) basis = basis.Scaled(Vector3.One * headScale);
            Parts[i].Transform = new Transform3D(basis, ToGodot(OniSpace.ToEngine(offset)));
        }
    }

    /// <summary>The pelvis position in world space (engine units).</summary>
    public Vector3 PelvisPosition => Parts[0].GlobalPosition;

    public void SetDimmed(bool dimmed)
    {
        for (int i = 0; i < Instances.Length; i++)
            Instances[i].MaterialOverride = dimmed ? Assets.DimmedMaterials[i] : Assets.Materials[i];
    }

    internal static Vector3 ToGodot(OniVector3 v) => new(v.X, v.Y, v.Z);
    internal static Quaternion ToGodot(OniQuaternion q) => new(q.X, q.Y, q.Z, q.W);
}

/// <summary>Turns a domain <see cref="Character"/> into Godot meshes and materials, and instantiates it as nodes.</summary>
public static class CharacterBuilder
{
    /// <summary>Albedo multiplier for characters that are not present at level start.</summary>
    public const float DimmedBrightness = 0.35f;

    /// <param name="textures">Uploads shared by the parts of this build, keyed by the loaded texture object (new objects on every
    /// load, so a cache must not outlive its batch: the caller clears it, and disposes the values, when it is done).</param>
    public static CharacterAssets Prepare(Character character, Dictionary<OniTexture, ImageTexture> textures)
    {
        int count = character.Body.Parts.Count;
        var meshes = new ArrayMesh[count];
        var materials = new StandardMaterial3D[count];
        var dimmed = new StandardMaterial3D[count];
        ImageTexture? checker = null;
        for (int i = 0; i < count; i++)
        {
            meshes[i] = BuildMesh(character.Body.Parts[i].Mesh);

            var source = character.Textures[i];
            Texture2D albedo = source is null ? checker ??= LevelBuilder.Checkerboard() : Upload(textures, source);
            materials[i] = CreateMaterial(source, albedo, Colors.White);
            dimmed[i] = CreateMaterial(source, albedo, new Color(DimmedBrightness, DimmedBrightness, DimmedBrightness));
        }
        return new CharacterAssets
        {
            Character = character, Meshes = meshes, Materials = materials, DimmedMaterials = dimmed,
            ShadowTexture = character.ShadowTexture is { } shadow ? Upload(textures, shadow) : null,
        };
    }

    /// <summary>Creates the nodes of one character in its idle pose (rest pose when it has no idle).</summary>
    public static BuiltCharacter Instantiate(CharacterAssets assets, bool dimmed = false)
    {
        var character = assets.Character;
        var root = new Node3D { Name = GodotNames.Of(character.ClassName) };
        var scaled = new Node3D { Name = GodotNames.Of("Body"), Scale = Vector3.One * character.BodyScale };
        root.AddChild(scaled);
        var parts = new Node3D[character.Body.Parts.Count];
        var instances = new MeshInstance3D[parts.Length];
        foreach (var part in character.Body.Parts)
        {
            parts[part.Index] = new Node3D { Name = GodotNames.Of(part.Name) };
            (part.Parent < 0 ? scaled : parts[part.Parent]).AddChild(parts[part.Index]);
            instances[part.Index] = new MeshInstance3D { Mesh = assets.Meshes[part.Index], Name = GodotNames.Of("Mesh") };
            parts[part.Index].AddChild(instances[part.Index]);
        }
        var built = new BuiltCharacter { Assets = assets, Root = root, Parts = parts, Instances = instances };
        built.SetDimmed(dimmed);
        built.Apply(character.IdlePose);
        return built;
    }

    /// <summary>
    /// A pre-placed corpse (CRSA, scripted-characters.md §10.2): one node per body part, each placed by its stored
    /// level-space matrix (rotation × class scale, then the part's origin); static, no hierarchy, no animation.
    /// </summary>
    public static Node3D InstantiateCorpse(CharacterAssets assets, System.Numerics.Matrix4x4[] pose, string name)
    {
        var root = new Node3D { Name = GodotNames.Of(name) };
        int count = System.Math.Min(pose.Length, assets.Meshes.Length);
        for (int i = 0; i < count; i++)
            root.AddChild(new MeshInstance3D
            {
                Name = GodotNames.Of(assets.Character.Body.Parts[i].Name), Mesh = assets.Meshes[i], MaterialOverride = assets.Materials[i],
                Transform = LevelObjectsView.ToGodot(pose[i]),
            });
        return root;
    }

    /// <summary>A part mesh (an M3GM: body parts, weapons, particle geometry) in engine space as one triangle surface.</summary>
    internal static ArrayMesh BuildMesh(PartMesh part)
    {
        var mesh = part.ToEngine();
        using var arrays = new SurfaceArrays();
        arrays.Set(Mesh.ArrayType.Vertex, System.Array.ConvertAll(mesh.Positions, BuiltCharacter.ToGodot));
        arrays.Set(Mesh.ArrayType.Normal, System.Array.ConvertAll(mesh.Normals, BuiltCharacter.ToGodot));
        arrays.Set(Mesh.ArrayType.TexUV, System.Array.ConvertAll(mesh.Uvs, uv => new Vector2(uv.X, uv.Y)));
        arrays.Set(Mesh.ArrayType.Index, mesh.Indices);
        var result = new ArrayMesh();
        if (mesh.Indices.Length > 0) arrays.AddTo(result, Mesh.PrimitiveType.Triangles);
        return result;
    }

    internal static ImageTexture Upload(Dictionary<OniTexture, ImageTexture> cache, OniTexture source)
    {
        if (cache.TryGetValue(source, out var existing)) return existing;
        using var image = Image.CreateFromData(source.Width, source.Height, false, Image.Format.Rgba8, source.Rgba);   // the texture keeps its own copy: let go of ours now, not at the garbage collector's leisure (a quit soon after a level start left them)
        image.GenerateMipmaps();
        return cache[source] = ImageTexture.CreateFromImage(image);
    }

    internal static StandardMaterial3D CreateMaterial(OniTexture? source, Texture2D albedo, Color tint)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoTexture = albedo,
            AlbedoColor = tint,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            TextureRepeat = LevelBuilder.Repeats(source),
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        };
        if (source?.AlphaIsOpacity == true)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = 0.5f;
        }
        return material;
    }
}
