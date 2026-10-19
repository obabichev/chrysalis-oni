using System;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using NVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// The player's weapon HUD (milestone 4b spec §1, §3.4; weapons.md §6): the weapon's crosshair at the screen centre
/// (where the shots go, R-AimPoint), its Locked texture while the aim ray is on a character, scaled with the aim
/// distance for ScaleCrosshair weapons; the laser sight of HasLaserSight weapons (w1, w3) from the drawn gun's laser
/// origin toward the aim point (along the barrel when the point is more than <see cref="Weapon.MaxAimTurn"/> off it) to
/// the first hit, at most LaserMaxLength; and the ammo meter in the bottom-right corner (the weapon's icon in the
/// middle, its Empty texture covered clockwise by its Fill texture as far as the magazine is full, additive like
/// Oni's HUD; the rounds and the spares as text). The crosshair and the laser show while a weapon is drawn, the meter
/// while she carries one. The nodes are children of the parent and freed with it.
/// </summary>
public sealed class WeaponHud
{
    /// <summary>The laser's width in units (<c>fx_laser_width</c> 0.2).</summary>
    public const float LaserWidth = 0.2f;

    /// <summary>ScaleCrosshair: the size is × (<see cref="CrosshairDistance"/> / distance)^<see cref="CrosshairPower"/>, clamped.</summary>
    public const float CrosshairDistance = 100, CrosshairPower = 0.3f, CrosshairMinScale = 0.5f, CrosshairMaxScale = 1.5f;

    /// <summary>The meter's size in pixels and its margin from the screen corner.</summary>
    public const float MeterSize = 96, MeterMargin = 24;

    private readonly CanvasLayer _layer = new() { Name = "WeaponHud" };
    private readonly TextureRect _crosshair = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
    private readonly TextureProgressBar _meter = new()
    {
        FillMode = (int)TextureProgressBar.FillModeEnum.Clockwise, NinePatchStretch = true,
        MouseFilter = Control.MouseFilterEnum.Ignore, MinValue = 0, Step = 0,
    };
    private readonly TextureRect _icon = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
    /// <summary>The rounds line's width in pixels: right-aligned above the meter, so "holstered" or "reloading" stays on screen.</summary>
    public const float RoundsWidth = 320;

    private readonly Label _rounds = new()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Right,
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
        // Oni's HUD textures are drawn additively (black is clear).
        var additive = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _meter.Material = _icon.Material = additive;
        parent.AddChild(_layer);
        _layer.AddChild(_crosshair);
        _layer.AddChild(_meter);
        _layer.AddChild(_icon);
        _layer.AddChild(_rounds);
        _laser.MaterialOverride = _laserMaterial;
        parent.AddChild(_laser);
        Hide();
    }

    /// <summary>The laser's end point in the last frame (Oni units), null when no laser was drawn.</summary>
    public NVector3? LaserEnd { get; private set; }

    /// <summary>
    /// Draws the HUD for <paramref name="player"/>: <paramref name="aimPoint"/> is where the centre ray
    /// <paramref name="ray"/> meets the world, <paramref name="locked"/> whether it is on a character;
    /// <paramref name="gun"/> is the drawn weapon's global transform (engine space), null when none is shown.
    /// </summary>
    public void Render(Fighter player, AimRay ray, NVector3 aimPoint, bool locked, WeaponAssets assets, Transform3D? gun,
        Camera3D camera)
    {
        if (player.Weapon is not { } weapon || !player.Alive)
        {
            Hide();
            return;
        }
        var data = weapon.Class.Data;
        var size = _layer.GetViewport().GetVisibleRect().Size;

        // Crosshair: at the centre while drawn.
        var crosshair = locked && weapon.Class.CrosshairLocked is not null ? data.Locked : data.Normal;
        var texture = assets.TextureOf(locked ? weapon.Class.CrosshairLocked ?? weapon.Class.Crosshair : weapon.Class.Crosshair);
        _crosshair.Visible = player.Armed && texture is not null;
        if (_crosshair.Visible)
        {
            float scale = crosshair.Scale > 0 ? crosshair.Scale : 1;
            if ((data.Flags & WeaponFlags.ScaleCrosshair) != 0)
            {
                float distance = MathF.Max(NVector3.Distance(ray.Origin, aimPoint), 1);
                scale *= Math.Clamp(MathF.Pow(CrosshairDistance / distance, CrosshairPower), CrosshairMinScale, CrosshairMaxScale);
            }
            var extent = texture!.GetSize() * scale;
            _crosshair.Texture = texture;
            _crosshair.Size = extent;
            _crosshair.Position = (size - extent) / 2;
            _crosshair.Modulate = Argb(crosshair.Color);
        }

        // Ammo meter: Empty under, Fill over, filled clockwise by the magazine.
        var empty = assets.TextureOf(weapon.Class.AmmoEmpty);
        var fill = assets.TextureOf(weapon.Class.AmmoFill);
        _meter.Visible = empty is not null || fill is not null;
        var corner = size - new Vector2(MeterMargin + MeterSize, MeterMargin + MeterSize);
        _meter.TextureUnder = empty;
        _meter.TextureProgress = fill;
        _meter.Size = new Vector2(MeterSize, MeterSize);
        _meter.Position = corner;
        _meter.MaxValue = Math.Max((int)data.MaxShots, 1);
        _meter.Value = weapon.Magazine;
        _icon.Texture = assets.TextureOf(weapon.Class.AmmoIcon);
        _icon.Visible = _icon.Texture is not null;
        _icon.Size = new Vector2(MeterSize, MeterSize) / 2;
        _icon.Position = corner + new Vector2(MeterSize / 4, MeterSize / 4);
        _rounds.Visible = true;
        _rounds.Text = $"{weapon.Magazine}/{data.MaxShots}  +{player.Inventory.Spares(weapon.Class.UsesCells)}" +
                       (player.Holstered ? "  holstered" : player.Reloading ? "  reloading" : "");
        _rounds.Size = new Vector2(RoundsWidth, 24);
        _rounds.Position = corner + new Vector2(MeterSize - RoundsWidth, -28);

        // Laser: from the drawn gun's laser origin toward the aim point (the barrel within MaxAimTurn), to the first hit.
        LaserEnd = null;
        _laser.Visible = false;
        if (!player.Armed || (data.Flags & WeaponFlags.HasLaserSight) == 0 || gun is not { } g || player.World is not { } world)
            return;
        var origin = Oni(g * Godot(data.LaserOrigin * OniSpace.Scale));
        var barrel = Oni(g.Basis * Godot(data.LaserDirection));
        if (barrel.LengthSquared() < 1e-8f) return;
        barrel = NVector3.Normalize(barrel);
        var toAim = aimPoint - origin;
        var direction = toAim.LengthSquared() > 1e-6f && NVector3.Dot(NVector3.Normalize(toAim), barrel) >= MathF.Cos(Weapon.MaxAimTurn)
            ? NVector3.Normalize(toAim)
            : barrel;
        var (end, _) = world.Aim(new AimRay(origin, direction), player, data.LaserMaxLength > 0 ? data.LaserMaxLength : 5000);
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
        _crosshair.Visible = _meter.Visible = _icon.Visible = _rounds.Visible = _laser.Visible = false;
        LaserEnd = null;
    }

    /// <summary>A 0xAARRGGBB colour (bytes B, G, R, A in the file); a zero alpha counts as opaque.</summary>
    private static Color Argb(uint argb)
    {
        float a = (argb >> 24) / 255f;
        return new Color(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, a > 0 ? a : 1);
    }

    private static Vector3 Godot(NVector3 v) => new(v.X, v.Y, v.Z);

    private static NVector3 Oni(Vector3 engine) => new(engine.X / OniSpace.Scale, engine.Y / OniSpace.Scale, engine.Z / OniSpace.Scale);
}
