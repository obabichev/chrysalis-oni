using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A weapon or power-up lying in the world (docs/formats/weapons.md §2.2, §5): placed by the level or dropped. It falls
/// to the floor and rests there, a weapon at its class's HoveringHeight above it (R-Drop); with fading on (off by
/// default, <see cref="CombatSettings.DisableFade"/>) a dropped weapon lies <see cref="Pickups.FreeTicks"/>, then fades
/// out over <see cref="Pickups.FadeTicks"/> and is gone, unless its class has NoFade. Weapons and every power-up can be
/// picked up (<see cref="Collectable"/>; ruling "Power-ups" of milestone 5a).
/// </summary>
public sealed partial class WorldItem
{
    private float _fallSpeed;

    internal WorldItem(int id, Weapon? weapon, PowerUpKind? powerUp, Vector3 position, float fadeLeft)
    {
        Id = id;
        Weapon = weapon;
        PowerUp = powerUp;
        Position = PreviousPosition = position;
        FadeLeft = fadeLeft;
    }

    /// <summary>Unique within its world, in creation order.</summary>
    public int Id { get; }
    public Weapon? Weapon { get; }
    public PowerUpKind? PowerUp { get; }

    /// <summary>The weapon's grip point (or the power-up's base) in the world, Oni units.</summary>
    public Vector3 Position { get; private set; }

    /// <summary>The position before the last tick, for render interpolation.</summary>
    public Vector3 PreviousPosition { get; private set; }

    /// <summary>Radians about +Y (the placement's rotation, or the dropper's facing).</summary>
    public float Facing { get; internal set; }

    /// <summary>Ticks since it was put in the world.</summary>
    public int Age { get; private set; }

    /// <summary>At rest on the floor (or hovering above it); only then can it be picked up.</summary>
    public bool Landed { get; private set; }

    /// <summary>Weapons and every power-up (clips, cells, hypos, shields, cloaks, the LSI).</summary>
    public bool Collectable => Weapon is not null || PowerUp is not null;

    /// <summary>Ticks until it is gone (free time and fade together); +∞ for placed items, NoFade weapons and with fading off.</summary>
    public float FadeLeft { get; private set; }

    /// <summary>R-Drop: 1 until its last <see cref="Pickups.FadeTicks"/>, then falling linearly to 0 as it fades out.</summary>
    public float Opacity => float.IsFinite(FadeLeft) ? Math.Clamp(FadeLeft / Pickups.FadeTicks, 0, 1) : 1;

    /// <summary>Picked up or faded: it has left the world.</summary>
    public bool Gone { get; internal set; }

    /// <summary>The height above the floor it rests at: the weapon's HoveringHeight, 0 for power-ups.</summary>
    public float RestHeight => Weapon?.Class.Data.HoveringHeight ?? 0;

    /// <summary>One tick: falling at the particles' gravity until it rests on the floor below, then the fade countdown.</summary>
    internal void Step(ICollisionWorld level, CombatSettings settings)
    {
        PreviousPosition = Position;
        Age++;
        if (!Landed)
        {
            _fallSpeed += settings.ParticleGravity;
            float y = Position.Y - _fallSpeed;
            if (level.FindFloor(Position, Pickups.FloorAbove, Pickups.FloorBelow) is { } floor && y <= floor + RestHeight)
            {
                y = floor + RestHeight;
                Landed = true;
                _fallSpeed = 0;
            }
            Position = Position with { Y = y };
            if (!Landed && Age > Pickups.FallLimit) Gone = true;   // fell out of the level
        }
        if (float.IsFinite(FadeLeft) && --FadeLeft <= 0) Gone = true;
    }

    public override string ToString() => $"{(object?)Weapon?.Class.Name ?? PowerUp}#{Id}";
}

/// <summary>Who can pick up what (docs/formats/weapons.md §5.3, R-PickupRadius, R-Pickup).</summary>
public static class Pickups
{
    /// <summary>
    /// R-PickupRadius: horizontal reach from the feet to the handle point. The original's value is unknown; 8 is her
    /// 3.5-unit capsule plus 4.5, so what lies on furniture she leans on is in reach: level 1's training counter keeps
    /// her feet 6.5–6.9 units from the rifle's handle point (flag 7045) and up to 7.9 from the pistol's (7042), and the
    /// script waits for her Pickup_Rifle(_Mid) from the floor (playtest 4; 6 reached them only by climbing on).
    /// </summary>
    public const float Radius = 8;

    /// <summary>R-PickupRadius: how far below the feet an item can be reached.</summary>
    public const float Height = 4;

    /// <summary>R-Pickup: an item this far above the feet (up to <see cref="MidHigh"/>) takes the Mid pickup.</summary>
    public const float MidLow = 6, MidHigh = 14;

    /// <summary>R-Drop: a fading dropped weapon lies this many ticks before it starts to fade out [L].</summary>
    public const int FreeTicks = 4800;

    /// <summary>R-Drop: then it fades out over this many ticks and is gone [L] (wp_fadetime 360 is registered but unused).</summary>
    public const int FadeTicks = 600;

    /// <summary>A falling item looks for the floor this far above and below itself.</summary>
    internal const float FloorAbove = 2, FloorBelow = 4000;

    /// <summary>An item still falling after this many ticks has left the level.</summary>
    internal const int FallLimit = 600;

    /// <summary>The point a fighter must reach: a weapon's position plus its PickupHandleOffset on world axes (an original quirk).</summary>
    public static Vector3 HandlePoint(WorldItem item) =>
        item.Position + (item.Weapon?.Class.Data.PickupHandleOffset ?? Vector3.Zero);

    /// <summary>
    /// A landed, collectable item whose handle point is within <see cref="Radius"/> of her feet horizontally and from
    /// <see cref="Height"/> below them to <see cref="MidHigh"/> above.
    /// </summary>
    public static bool InReach(Fighter fighter, WorldItem item)
    {
        if (item.Gone || !item.Landed || !item.Collectable) return false;
        var d = HandlePoint(item) - fighter.Position;
        return d.X * d.X + d.Z * d.Z <= Radius * Radius && d.Y >= -Height && d.Y <= MidHigh;
    }

    /// <summary>R-Pickup: the item is high enough for the Mid pickup.</summary>
    public static bool IsMid(Fighter fighter, WorldItem item) => HandlePoint(item).Y - fighter.Position.Y >= MidLow;

    /// <summary>The nearest item in reach (horizontally; the lower id on a tie), null when none.</summary>
    public static WorldItem? Nearest(CombatWorld world, Fighter fighter)
    {
        WorldItem? best = null;
        float bestDistance = float.MaxValue;
        foreach (var item in world.Items)
        {
            if (!InReach(fighter, item)) continue;
            var d = HandlePoint(item) - fighter.Position;
            float distance = d.X * d.X + d.Z * d.Z;
            if (distance < bestDistance)
            {
                best = item;
                bestDistance = distance;
            }
        }
        return best;
    }
}

/// <summary>The level's placed weapons and power-ups (weapons.md §5.2) put into a combat world.</summary>
public static class LevelItems
{
    /// <summary>
    /// Every WEAP placement as a full weapon of its class (R-PlacedAmmo; an unknown class is skipped) and every PWRU
    /// placement, at their positions and Y rotations; placed items never fade.
    /// </summary>
    public static void Populate(CombatWorld world, IReadOnlyList<WeaponPlacement> weapons, IReadOnlyList<PowerUpPlacement> powerUps,
        Armory armory)
    {
        foreach (var w in weapons)
        {
            if (armory.Find(w.WeaponClass) is null) continue;
            world.AddItem(armory.Create(w.WeaponClass), w.Position, placed: true).Facing = w.Rotation.Y * MathF.PI / 180f;
        }
        foreach (var p in powerUps) world.AddItem(p.Kind, p.Position).Facing = p.Rotation.Y * MathF.PI / 180f;
    }
}
