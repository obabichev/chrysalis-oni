using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Godot resources of a data set's weapons (milestone 4b spec §3.4), made on first use and shared by every view: each
/// weapon class's mesh with its own texture, and the uploads of its HUD and floor-glow textures. One per
/// <see cref="Armory"/> (Main keeps it with the armory for the data set).
/// </summary>
public sealed class WeaponAssets
{
    private readonly Dictionary<WeaponClass, Mesh?> _meshes = new();
    private readonly Dictionary<OniTexture, ImageTexture> _textures = new();

    public WeaponAssets(Armory armory) => Armory = armory;

    public Armory Armory { get; }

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
}
