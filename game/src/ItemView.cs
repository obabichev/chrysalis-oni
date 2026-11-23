using System;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// A weapon or power-up lying in the level (milestone 4b spec §3.4, weapons.md §2.2): a weapon is its mesh lying level
/// (barrel along its facing, weapon +Z up) at its position, which hovers at HoveringHeight, with the Glow texture
/// (GlowAmmo while loaded) on the floor under its bounding box once it has landed, a square as long as the weapon
/// scaled by GlowTextureScale; a power-up is its game-settings model standing on its position with its glow under it
/// (weapons.md §5.1), or a placeholder box coloured by kind when the data has no model. A fading dropped weapon turns
/// transparent with its <see cref="WorldItem.Opacity"/> (R-Drop: over its last <see cref="Pickups.FadeTicks"/> ticks).
/// </summary>
public sealed class ItemView
{
    /// <summary>The glow lies this far above the floor (units), against z-fighting.</summary>
    public const float GlowLift = 0.05f;

    /// <summary>A power-up's glow is drawn at a third of full alpha [L].</summary>
    public const float PowerUpGlowAlpha = 1f / 3;

    /// <summary>The placeholder power-up box's size in units (x, y, z) and how far its base floats above the placement.</summary>
    public static readonly System.Numerics.Vector3 PowerUpSize = new(2.4f, 1.6f, 1.6f);

    private readonly Node3D _root = new();
    private readonly GeometryInstance3D _body;
    private readonly MeshInstance3D? _glow;
    private readonly StandardMaterial3D? _glowMaterial;
    private readonly Texture2D? _glowEmpty, _glowLoaded;

    public ItemView(WorldItem item, WeaponAssets assets, Node parent)
    {
        Item = item;
        _root.Name = GodotNames.Of($"Item_{item}");
        if (item.Weapon is { } weapon)
        {
            var c = weapon.Class;
            _body = new MeshInstance3D { Name = GodotNames.Of("Weapon"), Mesh = assets.MeshOf(c), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            // Weapon space is X forward, Y left, Z up; lying level, its X is the facing direction and its Z world up.
            _body.Basis = new Basis(new Vector3(0, 0, 1), new Vector3(1, 0, 0), new Vector3(0, 1, 0));
            _glowEmpty = assets.TextureOf(c.Glow);
            _glowLoaded = assets.TextureOf(c.GlowAmmo) ?? _glowEmpty;
            if (_glowLoaded is not null && c.Mesh is { } mesh)
            {
                var (min, max) = Bounds(mesh);
                var scale = c.Data.GlowTextureScale;
                // A square as long as the weapon (the glow textures are round blobs), times GlowTextureScale.
                float length = (max.X - min.X) * OniSpace.Scale;
                var size = new Vector2(length * scale.Y, length * scale.X);
                _glowMaterial = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    AlbedoTexture = _glowLoaded,
                };
                // Under the weapon's bounding box: its centre in weapon X (forward) and Y (left), on the floor.
                var centre = (min + max) / 2;
                _glow = new MeshInstance3D
                {
                    Name = GodotNames.Of("Glow"),
                    Mesh = new PlaneMesh { Size = size },
                    MaterialOverride = _glowMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(centre.Y, GlowLift - item.RestHeight, centre.X) * OniSpace.Scale,
                };
            }
        }
        else if (assets.PowerUp(item.PowerUp!.Value) is { Model: { } model } look)
        {
            // The original [L]: the model turned by the item's facing, its lowest point at the item's position, the glow
            // lying flat 0.1 units above that at a third of full alpha (weapons.md §5.1). No spin, no bob.
            float bottom = model.GetAabb().Position.Y;
            _body = new MeshInstance3D
            {
                Name = GodotNames.Of($"{item.PowerUp}"), Mesh = model, Position = new Vector3(0, -bottom, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            if (look.Glow is { } glow)
            {
                var glowSize = look.GlowSize * OniSpace.Scale;
                _glowMaterial = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    AlbedoTexture = glow,
                    AlbedoColor = new Color(1, 1, 1, PowerUpGlowAlpha),
                };
                _glow = new MeshInstance3D
                {
                    Name = GodotNames.Of("Glow"),
                    Mesh = new PlaneMesh { Size = new Vector2(glowSize.X, glowSize.Y) },
                    MaterialOverride = _glowMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(0, 0.1f * OniSpace.Scale, 0),
                };
            }
        }
        else
        {
            var size = PowerUpSize * OniSpace.Scale;
            _body = new MeshInstance3D
            {
                Name = GodotNames.Of($"{item.PowerUp}"),
                Mesh = new BoxMesh { Size = new Vector3(size.X, size.Y, size.Z) },
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = ColourOf(item.PowerUp!.Value),
                },
                Position = new Vector3(0, size.Y / 2, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
        }
        _root.AddChild(_body);
        if (_glow is not null) _root.AddChild(_glow);
        parent.AddChild(_root);
        Render(1);
    }

    public WorldItem Item { get; }

    /// <summary>The placeholder colour of a power-up: clips red, cells green, hypos white, shields blue, cloaks violet, LSI yellow.</summary>
    public static Color ColourOf(PowerUpKind kind) => kind switch
    {
        PowerUpKind.Ammo => new Color(0.9f, 0.15f, 0.1f),
        PowerUpKind.EnergyCell => new Color(0.2f, 0.9f, 0.25f),
        PowerUpKind.Hypo => new Color(0.95f, 0.95f, 0.95f),
        PowerUpKind.Shield => new Color(0.2f, 0.45f, 1f),
        PowerUpKind.Invisibility => new Color(0.65f, 0.3f, 0.95f),
        _ => new Color(1f, 0.85f, 0.1f),
    };

    /// <summary>Places the item between its last two ticks; the glow shows once it has landed (loaded or empty).</summary>
    public void Render(float alpha)
    {
        var item = Item;
        var at = OniSpace.ToEngine(System.Numerics.Vector3.Lerp(item.PreviousPosition, item.Position, Math.Clamp(alpha, 0, 1)));
        _root.Position = new Vector3(at.X, at.Y, at.Z);
        _root.Rotation = new Vector3(0, item.Facing, 0);
        float fade = item.Opacity;
        _body.Transparency = 1 - fade;
        if (_glow is null) return;
        if (item.Weapon is null)
        {
            _glowMaterial!.AlbedoColor = new Color(1, 1, 1, PowerUpGlowAlpha * fade);
            return;
        }
        _glow.Visible = item.Landed;
        _glowMaterial!.AlbedoTexture = item.Weapon.Magazine > 0 ? _glowLoaded : _glowEmpty ?? _glowLoaded;
        _glowMaterial.AlbedoColor = new Color(1, 1, 1, fade);
    }

    public void Free() => _root.QueueFree();

    private static (System.Numerics.Vector3 Min, System.Numerics.Vector3 Max) Bounds(PartMesh mesh)
    {
        var min = new System.Numerics.Vector3(float.MaxValue);
        var max = new System.Numerics.Vector3(float.MinValue);
        foreach (var p in mesh.Positions)
        {
            min = System.Numerics.Vector3.Min(min, p);
            max = System.Numerics.Vector3.Max(max, p);
        }
        return (min, max);
    }
}
