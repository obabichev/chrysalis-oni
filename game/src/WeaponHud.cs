using System;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using OniNextgen.Game.Controls;

namespace OniNextgen.Game;

/// <summary>
/// The player's weapon HUD (milestone 4b spec §1, §3.4; weapons.md §6, R-Crosshair, R-LaserSight): the weapon's
/// crosshair where the drawn gun's barrel ray first meets the level or a character (projected to the screen, as in Oni;
/// hidden when that point is behind the camera), its Locked texture while that ray is on a character, scaled with the
/// distance for ScaleCrosshair weapons; the laser sight of HasLaserSight weapons (w1, w3) along the same ray from the
/// muzzle to the first hit, at most LaserMaxLength. The ray is <see cref="Weapon.Barrel"/>, the one the player's shots
/// leave on, so the laser, the crosshair and the shots agree. The crosshair and the laser show while a weapon is drawn;
/// the magazine, the spares and the ammo number are on the weapon dial (<see cref="HudDials"/>). The nodes are children
/// of the parent and freed with it.
/// </summary>
public sealed class WeaponHud
{
    /// <summary>The laser's width in units (<c>fx_laser_width</c> 0.2).</summary>
    public const float LaserWidth = 0.2f;

    /// <summary>ScaleCrosshair: the size is × (<see cref="CrosshairDistance"/> / distance)^<see cref="CrosshairPower"/>, clamped.</summary>
    public const float CrosshairDistance = 100, CrosshairPower = 0.3f, CrosshairMinScale = 0.5f, CrosshairMaxScale = 1.5f;

    private readonly CanvasLayer _layer = new() { Name = "WeaponHud" };
    private readonly TextureRect _crosshair = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
    private readonly MeshInstance3D _laser = new()
    {
        Name = "Laser", Mesh = new QuadMesh { Size = Vector2.One }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };
    private readonly StandardMaterial3D _laserMaterial = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    public WeaponHud(Node parent)
    {
        parent.AddChild(_layer);
        _layer.AddChild(_crosshair);
        _laser.MaterialOverride = _laserMaterial;
        parent.AddChild(_laser);
        Hide();
    }

    /// <summary>The laser's end point in the last frame (Oni units), null when no laser was drawn.</summary>
    public NVector3? LaserEnd { get; private set; }

    /// <summary>
    /// Draws the HUD for <paramref name="player"/>: <paramref name="barrel"/> is her barrel ray as the view shows it,
    /// the point it first meets and the character there (null when no weapon is drawn).
    /// </summary>
    public void Render(Fighter player, (AimRay Ray, NVector3 Hit, Fighter? Character)? barrel, WeaponAssets assets, Camera3D camera)
    {
        if (player.Weapon is not { } weapon || !player.Alive || barrel is not { } b)
        {
            Hide();
            return;
        }
        var data = weapon.Class.Data;
        var size = _layer.GetViewport().GetVisibleRect().Size;
        var hit = Godot(OniSpace.ToEngine(b.Hit));
        bool locked = b.Character is not null;

        // Crosshair (R-Crosshair): where the barrel ray hits, projected with the view.
        var crosshair = locked && weapon.Class.CrosshairLocked is not null ? data.Locked : data.Normal;
        var texture = assets.TextureOf(locked ? weapon.Class.CrosshairLocked ?? weapon.Class.Crosshair : weapon.Class.Crosshair);
        var local = camera.GlobalTransform.AffineInverse() * hit;
        var at = BarrelFraming.Project(new NVector3(local.X, local.Y, local.Z), camera.Fov, new NVector2(size.X, size.Y));
        _crosshair.Visible = player.Armed && texture is not null && at is not null;
        if (_crosshair.Visible)
        {
            float scale = crosshair.Scale > 0 ? crosshair.Scale : 1;
            if ((data.Flags & WeaponFlags.ScaleCrosshair) != 0)
            {
                float distance = MathF.Max(local.Length() / OniSpace.Scale, 1);
                scale *= Math.Clamp(MathF.Pow(CrosshairDistance / distance, CrosshairPower), CrosshairMinScale, CrosshairMaxScale);
            }
            var extent = texture!.GetSize() * scale;
            _crosshair.Texture = texture;
            _crosshair.Size = extent;
            _crosshair.Position = new Vector2(at!.Value.X, at.Value.Y) - extent / 2;
            _crosshair.Modulate = Argb(crosshair.Color);
        }

        // Laser (R-LaserSight): the barrel ray from the muzzle to the first hit, at most LaserMaxLength.
        LaserEnd = null;
        _laser.Visible = false;
        if (!player.Armed || (data.Flags & WeaponFlags.HasLaserSight) == 0) return;
        var origin = b.Ray.Origin;
        float max = data.LaserMaxLength > 0 ? data.LaserMaxLength : 5000;
        var end = NVector3.Distance(origin, b.Hit) <= max ? b.Hit : origin + b.Ray.Direction * max;
        LaserEnd = end;
        var from = Godot(OniSpace.ToEngine(origin));
        var to = Godot(OniSpace.ToEngine(end));
        var axis = to - from;
        float length = axis.Length();
        if (length < 1e-4f) return;
        axis /= length;
        var side = axis.Cross(camera.GlobalPosition - (from + to) / 2);
        side = side.LengthSquared() > 1e-10f ? side.Normalized() : camera.GlobalBasis.X;
        _laser.GlobalTransform = new Transform3D(
            new Basis(side * LaserWidth * OniSpace.Scale, axis * length, side.Cross(axis).Normalized()), (from + to) / 2);
        _laserMaterial.AlbedoColor = Argb(data.LaserColor);
        _laser.Visible = true;
    }

    public void Hide()
    {
        _crosshair.Visible = _laser.Visible = false;
        LaserEnd = null;
    }

    /// <summary>A 0xAARRGGBB colour (bytes B, G, R, A in the file); a zero alpha counts as opaque.</summary>
    private static Color Argb(uint argb)
    {
        float a = (argb >> 24) / 255f;
        return new Color(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, a > 0 ? a : 1);
    }

    private static Vector3 Godot(NVector3 v) => new(v.X, v.Y, v.Z);

}
