using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using NMatrix = System.Numerics.Matrix4x4;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The level's environment decals (particles.md §13, R-Decal): every environment particle (PART object, ENVP element,
/// object particle) whose class is a Decal is projected onto the level (<see cref="DecalProjector"/>) the first time it
/// is alive, as one mesh with its texture, and shown while its particle lives (<c>particle tag kill</c>/<c>create</c>
/// hide and show it; an object that moves rebuilds it). Its rectangle is 2·DecalScale × the class's Scale; it is lit by
/// the baked light under it unless the class has DecalFullBrightness, tinted by Tint × Alpha, and blended additively when
/// its texture is (TXMP AdditiveBlend; level 1's training-floor bands), else by its alpha. The decals impacts
/// leave (bullet holes, scorches; R-ImpactDecal) come from <see cref="ImpactDecals"/>: one mesh per look, rebuilt only when
/// it changes, whose vertex colours carry each decal's light, tint and fade.
/// </summary>
public sealed class DecalView
{
    /// <summary>The wrap angle when the class gives none it can be read from (degrees; every shipped decal has 60 or 120).</summary>
    private const float DefaultWrapAngle = 60;

    private readonly EnvironmentParticles _environment;
    private readonly ParticleWorld _particles;
    private readonly DecalSurfaces? _surfaces;
    private readonly WeaponAssets _assets;
    private readonly Node3D _root = new() { Name = "Decals" };
    private readonly Dictionary<EnvironmentParticle, Entry> _entries = new();
    private readonly HashSet<EnvironmentParticle> _seen = new();
    private readonly ImpactDecals? _impacts;
    private readonly Dictionary<ImpactDecals.Group, MeshInstance3D?> _impactMeshes = new();

    public DecalView(EnvironmentParticles environment, ParticleWorld particles, EnvironmentData? data, WeaponAssets assets, Node parent)
    {
        _environment = environment;
        _particles = particles;
        _surfaces = data is null ? null : DecalSurfaces.Build(data);
        _assets = assets;
        parent.AddChild(_root);
        if (_surfaces is null) return;
        _impacts = new ImpactDecals(particles, _surfaces);
        // Every impact decal's texture and material now, not on the first shot.
        var library = particles.Library;
        foreach (var effect in library.Impacts.Table.Effects)
            foreach (var entry in effect.Particles)
                if (library.Find(entry.ClassName) is { Display: ParticleDisplayType.Decal } cls) ImpactMesh(_impacts.GroupOf(cls));
    }

    /// <summary>Impact decals on the level in the last <see cref="Sync"/> (R-ImpactDecal), and their triangles.</summary>
    public int ImpactsShown => _impacts?.Shown ?? 0;

    public int ImpactTriangles => _impacts?.Triangles ?? 0;

    /// <summary>Decals shown in the last <see cref="Sync"/>.</summary>
    public int Shown { get; private set; }

    /// <summary>Shows the decals whose particle is alive and visible, hides the rest; builds new ones.</summary>
    public void Sync()
    {
        if (_surfaces is null) return;
        int shown = 0;
        _seen.Clear();
        foreach (var p in _environment.All)
        {
            _seen.Add(p);
            bool show = p.Live is { Alive: true, Hidden: false } live && live.Class.Display == ParticleDisplayType.Decal
                && (live.Class.Data.Flags2 & ParticleFlags2.Invisible) == 0;
            _entries.TryGetValue(p, out var entry);
            if (show && (entry is null || entry.Transform != p.Transform))
            {
                entry?.Instance?.QueueFree();
                _entries[p] = entry = Build(p, p.Live!);
            }
            if (entry?.Instance is { } instance)
            {
                instance.Visible = show;
                if (show) shown++;
            }
        }
        // An object's particles leave the list when it is killed.
        List<EnvironmentParticle>? gone = null;
        foreach (var p in _entries.Keys)
            if (!_seen.Contains(p)) (gone ??= new()).Add(p);
        if (gone is not null)
            foreach (var p in gone)
            {
                _entries[p].Instance?.QueueFree();
                _entries.Remove(p);
            }
        Shown = shown;
        SyncImpacts();
    }

    private void SyncImpacts()
    {
        if (_impacts is null) return;
        _impacts.Sync();
        foreach (var group in _impacts.Groups)
        {
            if (!group.Dirty) continue;
            group.Dirty = false;
            if (ImpactMesh(group) is not { } instance) continue;
            var mesh = (ArrayMesh)instance.Mesh;
            var material = instance.MaterialOverride;
            mesh.ClearSurfaces();
            instance.Visible = group.Indices.Count > 0;
            if (group.Indices.Count == 0) continue;
            var positions = new Vector3[group.Positions.Count];
            var uvs = new Vector2[positions.Length];
            var colours = new Color[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                var (at, uv, c) = (group.Positions[i], group.Uvs[i], group.Colours[i]);
                positions[i] = new Vector3(at.X, at.Y, at.Z);
                uvs[i] = new Vector2(uv.X, uv.Y);
                colours[i] = new Color(c.X, c.Y, c.Z, c.W);
            }
            var arrays = new Godot.Collections.Array();
            using var release = GodotPin.Scope(arrays);
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = positions;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Color] = colours;
            arrays[(int)Mesh.ArrayType.Index] = group.Indices.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            instance.MaterialOverride = material;
        }
    }

    /// <summary>The group's instance, made once (null without a texture); the colours come by vertex, so one material serves all.</summary>
    private MeshInstance3D? ImpactMesh(ImpactDecals.Group group)
    {
        if (_impactMeshes.TryGetValue(group, out var instance)) return instance;
        var (texture, source) = _assets.ParticleTexture(group.Texture);
        if (texture is not null)
        {
            instance = new MeshInstance3D
            {
                Name = $"Impact {group.Texture}", Mesh = new ArrayMesh { CustomAabb = new Aabb(-Vector3.One * 1e5f, Vector3.One * 2e5f) },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false,
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    VertexColorUseAsAlbedo = true,
                    VertexColorIsSrgb = !group.FullBright,
                    AlbedoTexture = texture,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                    TextureRepeat = false,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = source is not null && (source.Flags & TextureFlags.AdditiveBlend) != 0
                        ? BaseMaterial3D.BlendModeEnum.Add
                        : BaseMaterial3D.BlendModeEnum.Mix,
                },
            };
            _root.AddChild(instance);
        }
        return _impactMeshes[group] = instance;
    }

    public void Free()
    {
        _root.QueueFree();
        _entries.Clear();
        _impactMeshes.Clear();
    }

    private Entry Build(EnvironmentParticle p, Particle live)
    {
        var look = _particles.Look(live);
        var data = live.Class.Data;
        var half = p.DecalScale * look.Scale;
        var mesh = DecalProjector.Project(_surfaces!, p.Transform, half, WrapAngle(data.DecalWrapAngle));
        var (texture, source) = _assets.ParticleTexture(look.TexGeom);
        if (mesh.TriangleCount == 0 || texture is null) return new Entry(null, p.Transform);

        bool fullBright = (data.Flags2 & ParticleFlags2.DecalFullBrightness) != 0;
        var arrays = new Godot.Collections.Array();
        using var release = GodotPin.Scope(arrays);
        arrays.Resize((int)Mesh.ArrayType.Max);
        var positions = new Vector3[mesh.Positions.Length];
        var uvs = new Vector2[mesh.Uvs.Length];
        var colours = new Color[mesh.Light.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            var at = mesh.Positions[i];
            positions[i] = new Vector3(at.X, at.Y, at.Z);
            uvs[i] = new Vector2(mesh.Uvs[i].X, mesh.Uvs[i].Y);
            var l = mesh.Light[i];
            colours[i] = fullBright ? Colors.White : new Color(l.X, l.Y, l.Z);
        }
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = colours;
        arrays[(int)Mesh.ArrayType.Index] = mesh.Indices;
        var built = new ArrayMesh();
        built.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        uint tint = look.Tint;
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = !fullBright,
            AlbedoTexture = texture,
            AlbedoColor = new Color(((tint >> 16) & 0xFF) / 255f, ((tint >> 8) & 0xFF) / 255f, (tint & 0xFF) / 255f,
                Math.Clamp((tint >> 24) / 255f * look.Alpha, 0, 1)),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            TextureRepeat = false,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = source is not null && (source.Flags & TextureFlags.AdditiveBlend) != 0
                ? BaseMaterial3D.BlendModeEnum.Add
                : BaseMaterial3D.BlendModeEnum.Mix,
        };
        built.SurfaceSetMaterial(0, material);
        var instance = new MeshInstance3D
        {
            Name = $"{p.ClassName}{(p.Tag.Length > 0 ? " " + p.Tag : "")}", Mesh = built,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _root.AddChild(instance);
        return new Entry(instance, p.Transform);
    }

    private static float WrapAngle(ParticleValue value) => value.Kind switch
    {
        ParticleValueKind.Float => value.A,
        ParticleValueKind.FloatRandom => (value.A + value.B) / 2,
        ParticleValueKind.FloatBellCurve => value.A,
        _ => DefaultWrapAngle,
    };

    private sealed record Entry(MeshInstance3D? Instance, NMatrix Transform);
}
