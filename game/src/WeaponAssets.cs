using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>The decoded art of one particle TexGeom: a texture, or an M3GM with its texture (null when it does not load).</summary>
public sealed record ParticleArt(OniTexture? Texture, PartMesh? Mesh, OniTexture? MeshTexture);

/// <summary>An animated particle texture on the GPU: every frame one layer.</summary>
public sealed record ParticleFrameArray(Texture2DArray Layers, OniNextgen.Formats.Domain.TextureAnimation Animation);

/// <summary>
/// Godot resources of a data set's weapons (milestone 4b spec §3.4), made on first use and shared by every view: each
/// weapon class's mesh with its own texture, the uploads of its HUD and floor-glow textures, and the particles'
/// textures and geometries by TexGeom. One per <see cref="Armory"/> (Main keeps it with the armory for the data set).
/// </summary>
public sealed class WeaponAssets
{
    private readonly Dictionary<WeaponClass, Mesh?> _meshes = new();
    private readonly Dictionary<OniTexture, ImageTexture> _textures = new();
    private readonly IReadOnlyDictionary<string, ParticleArt> _particleArt;
    private IReadOnlyDictionary<string, ParticleArt> _levelArt = new Dictionary<string, ParticleArt>();
    private readonly Dictionary<string, (Texture2D?, Mesh?)> _particles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ParticleFrameArray?> _frameArrays = new(StringComparer.Ordinal);

    /// <param name="particleArt">The particles' decoded art by instance name (<see cref="DecodeParticleArt"/>).</param>
    public WeaponAssets(Armory armory, IReadOnlyDictionary<string, ParticleArt>? particleArt = null)
    {
        Armory = armory;
        _particleArt = particleArt ?? new Dictionary<string, ParticleArt>();
    }

    public Armory Armory { get; }

    /// <summary>The armory's particle art (level0), by instance name.</summary>
    public IReadOnlyDictionary<string, ParticleArt> ParticleArt => _particleArt;

    /// <summary>
    /// The art of the current level's environment particle classes that the armory's art lacks (milestone 5a:
    /// forcefields, lock lights, steam…); replaces the previous level's.
    /// </summary>
    public void SetLevelParticleArt(IReadOnlyDictionary<string, ParticleArt> art)
    {
        foreach (string key in _levelArt.Keys)
        {
            _particles.Remove(key);
            _frameArrays.Remove(key);
        }
        _levelArt = art;
    }

    /// <summary>The weapon's M3GM in engine units with its texture (unshaded, as the characters), null when it has none.</summary>
    public Mesh? MeshOf(WeaponClass weaponClass)
    {
        if (_meshes.TryGetValue(weaponClass, out var cached)) return cached;
        Mesh? mesh = null;
        if (weaponClass.Mesh is { } part)
        {
            var built = CharacterBuilder.BuildMesh(part);
            if (built.GetSurfaceCount() > 0)
            {
                var albedo = TextureOf(weaponClass.MeshTexture) ?? LevelBuilder.Checkerboard();
                built.SurfaceSetMaterial(0, CharacterBuilder.CreateMaterial(weaponClass.MeshTexture, albedo, Colors.White));
                mesh = built;
            }
        }
        return _meshes[weaponClass] = mesh;
    }

    /// <summary>A decoded texture uploaded once (mipmapped), null for null.</summary>
    public Texture2D? TextureOf(OniTexture? texture) => texture is null ? null : CharacterBuilder.Upload(_textures, texture);

    /// <summary>
    /// A particle's TexGeom (particles.md §8): its texture (<c>TXMP</c>) or, for Geometry particles, its mesh (<c>M3GM</c>,
    /// with the M3GM's texture as material); nulls when it does not exist or did not decode.
    /// </summary>
    public (Texture2D? Texture, Mesh? Mesh) Particle(string texGeom, bool geometry)
    {
        string key = (geometry ? M3gm.Id : Txmp.Id) + texGeom;
        if (_particles.TryGetValue(key, out var cached)) return cached;
        (Texture2D?, Mesh?) result = (null, null);
        if (_particleArt.TryGetValue(key, out var art) || _levelArt.TryGetValue(key, out art))
        {
            if (art.Mesh is { } part && CharacterBuilder.BuildMesh(part) is { } mesh && mesh.GetSurfaceCount() > 0)
            {
                var albedo = TextureOf(art.MeshTexture) ?? LevelBuilder.Checkerboard();
                mesh.SurfaceSetMaterial(0, CharacterBuilder.CreateMaterial(art.MeshTexture, albedo, Colors.White));
                result = (null, mesh);
            }
            else
            {
                result = (TextureOf(art.Texture), null);
            }
        }
        return _particles[key] = result;
    }

    /// <summary>
    /// A particle texture whose frame depends on the particle or the tick, its frames the layers of one array uploaded once
    /// (particles.md R-TextureFrame). Null when it has one frame to show for good: <see cref="Particle"/> serves it.
    /// </summary>
    public ParticleFrameArray? ParticleFrames(string texGeom)
    {
        string key = Txmp.Id + texGeom;
        if (_frameArrays.TryGetValue(key, out var cached)) return cached;
        ParticleFrameArray? result = null;
        if ((_particleArt.TryGetValue(key, out var art) || _levelArt.TryGetValue(key, out art))
            && art.Texture is { Animation: { IsStill: false } animation } source)
        {
            var images = new Godot.Collections.Array();
            using var release = GodotPin.Scope(images);
            var made = new List<Image>();
            for (int i = 0; i < animation.FrameCount; i++)
            {
                var frame = source.Frame(i);
                var image = Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Rgba);
                image.GenerateMipmaps();
                images.Add(image);
                made.Add(image);
            }
            var layers = new Texture2DArray();
            layers.CreateFromImages(new Godot.Collections.Array<Image>(images));
            foreach (var image in made) image.Dispose();   // the array keeps its own copy (see CharacterBuilder.Upload)
            result = new ParticleFrameArray(layers, animation);
        }
        return _frameArrays[key] = result;
    }

    /// <summary>A geometry particle's skin, null when it has none.</summary>
    public OniTexture? ParticleMeshTexture(string texGeom)
    {
        string key = M3gm.Id + texGeom;
        return _particleArt.TryGetValue(key, out var art) || _levelArt.TryGetValue(key, out art) ? art.MeshTexture : null;
    }

    /// <summary>A decoded texture uploaded, once.</summary>
    public Texture2D Upload(OniTexture texture) => TextureOf(texture)!;

    /// <summary>A particle's texture (<c>TXMP</c> + TexGeom) uploaded, with its decoded source (its flags); nulls when it
    /// does not exist or did not decode.</summary>
    public (Texture2D? Texture, OniTexture? Source) ParticleTexture(string texGeom)
    {
        string key = Txmp.Id + texGeom;
        var source = _particleArt.TryGetValue(key, out var art) || _levelArt.TryGetValue(key, out art) ? art.Texture : null;
        return (source is null ? null : Particle(texGeom, false).Texture, source);
    }

    /// <summary>
    /// Decodes the TexGeom of every particle class in <paramref name="library"/> from level <paramref name="level"/>'s
    /// file, then level0 (0: level0 only), keyed by instance name (<c>TXMP</c>/<c>M3GM</c> + TexGeom), leaving out the
    /// names <paramref name="known"/> already has: run off the main thread with the armory (level0) or the level (its
    /// environment particle classes). Names that exist nowhere (<c>w4_psm_e02</c>'s "case") are left out; undecodable
    /// ones are null art.
    /// </summary>
    public static IReadOnlyDictionary<string, ParticleArt> DecodeParticleArt(GameData data, ParticleLibrary library, int level = 0,
        IReadOnlyDictionary<string, ParticleArt>? known = null)
    {
        var wanted = library.Classes.Where(c => c.Data.TexGeom.Length > 0)
            .Select(c => (c.Data.TexGeom, c.Display == ParticleDisplayType.Geometry));
        return DecodeArt(data, wanted, level, known);
    }

    /// <summary>
    /// The art of the power-ups lying in levels (weapons.md §5.1): each kind's model (<c>M3GM</c>) and glow
    /// (<c>TXMP</c>) of level <paramref name="level"/>'s file, then level0 (the LSI's model is in level 1's file only),
    /// keyed like the particles' art so <see cref="Particle"/> serves them; names <paramref name="known"/> has are left
    /// out.
    /// </summary>
    public static IReadOnlyDictionary<string, ParticleArt> DecodePowerUpArt(GameData data, IReadOnlyList<PowerUpLook> looks, int level = 0,
        IReadOnlyDictionary<string, ParticleArt>? known = null) =>
        DecodeArt(data, looks.SelectMany(l => new[] { (l.Model, true), (l.Glow, false) }).Where(n => n.Item1.Length > 0), level, known);

    /// <summary>A power-up kind's model and glow (with its size in units); nulls when the data has none.</summary>
    public (Mesh? Model, Texture2D? Glow, System.Numerics.Vector2 GlowSize) PowerUp(PowerUpKind kind)
    {
        if ((int)kind >= Armory.PowerUps.Count) return (null, null, default);
        var look = Armory.PowerUps[(int)kind];
        return (look.Model.Length > 0 ? Particle(look.Model, true).Mesh : null,
            look.Glow.Length > 0 ? Particle(look.Glow, false).Texture : null, look.GlowSize);
    }

    private static Dictionary<string, ParticleArt> DecodeArt(GameData data, IEnumerable<(string Name, bool Geometry)> wanted, int level = 0,
        IReadOnlyDictionary<string, ParticleArt>? known = null)
    {
        var result = new Dictionary<string, ParticleArt>(StringComparer.Ordinal);
        using var files = data.OpenFiles(level);
        foreach (var (name, geometry) in wanted)
        {
            string key = (geometry ? M3gm.Id : Txmp.Id) + name;
            if (result.ContainsKey(key) || known?.ContainsKey(key) == true) continue;
            InstanceRef instance;
            if (files.Level.TryFind(key, out int index) && files.ResolvePlaceholder(new InstanceRef(files.Level, index)) is { } local)
                instance = local;
            else if (files.Globals.TryFind(key, out int global)) instance = new InstanceRef(files.Globals, global);
            else continue;
            try
            {
                result[key] = geometry
                    ? new ParticleArt(null, PartMeshLoader.Load(files, instance),
                        files.Resolve(instance, M3gm.Read(instance).Texture) is { } txmp ? TextureLoader.Load(txmp) : null)
                    : new ParticleArt(TextureLoader.Load(instance), null, null);
            }
            catch (OniFormatException)
            {
                result[key] = new ParticleArt(null, null, null);
            }
        }
        return result;
    }
}
