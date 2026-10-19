using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A testing aid (B in Play, <c>--armory</c>; not in the original): every real weapon of the armory
/// (<see cref="Armory.RealWeapons"/>) laid in a row across Konoko's facing, <see cref="Ahead"/> in front of her and
/// <see cref="Spacing"/> apart, w1 on her left, each full and pointing her way of facing, with <see cref="Spares"/> spares
/// of its ammo kind (ballistic clips, or energy cells for the cell weapons) just beyond it. Everything starts
/// <see cref="DropHeight"/> above her feet and falls to whatever floor is below (an item over a wall or a hole lands where
/// it lands); none of it fades. Laying the rack again first takes away what is left of the previous one (items picked
/// up are no longer the rack's).
/// </summary>
public sealed class WeaponRack
{
    /// <summary>How far in front of her the row lies (units: 3 m).</summary>
    public const float Ahead = 30;

    /// <summary>The distance between neighbouring weapons (units: 1.75 m).</summary>
    public const float Spacing = 17.5f;

    /// <summary>The spares lie this much further ahead than their weapon…</summary>
    public const float SparesAhead = 6;

    /// <summary>…this far apart, side by side.</summary>
    public const float SpareGap = 4;

    /// <summary>Spare clips or cells per weapon.</summary>
    public const int Spares = 2;

    /// <summary>The items start this far above her feet and fall to the floor.</summary>
    public const float DropHeight = 8;

    private readonly List<WorldItem> _laid = new();

    /// <summary>
    /// Takes away the previous rack's items still lying in the world, then lays a new one in front of
    /// <paramref name="fighter"/>; its items in creation order (each weapon, then its spares).
    /// </summary>
    public IReadOnlyList<WorldItem> Lay(CombatWorld world, Armory armory, Fighter fighter)
    {
        Clear(world);
        float facing = fighter.Facing;
        var ahead = new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing));
        var right = new Vector3(-ahead.Z, 0, ahead.X);   // ahead × up: Oni space is right-handed, Y up
        var origin = fighter.Position + Vector3.UnitY * DropHeight + ahead * Ahead;
        var names = armory.RealWeapons;
        for (int n = 0; n < names.Count; n++)
        {
            var at = origin + right * ((n - (names.Count - 1) / 2f) * Spacing);
            var weapon = armory.Create(names[n]);
            var item = world.AddItem(weapon, at, placed: true);
            item.Facing = facing;
            _laid.Add(item);
            var kind = weapon.Class.UsesCells ? PowerUpKind.EnergyCell : PowerUpKind.Ammo;
            for (int s = 0; s < Spares; s++)
            {
                var spare = world.AddItem(kind, at + ahead * SparesAhead + right * ((s - (Spares - 1) / 2f) * SpareGap));
                spare.Facing = facing;
                _laid.Add(spare);
            }
        }
        return _laid.ToList();
    }

    /// <summary>Takes away the rack's items that still lie in the world.</summary>
    public void Clear(CombatWorld world)
    {
        foreach (var item in _laid)
            if (world.Items.Contains(item)) world.RemoveItem(item);
        _laid.Clear();
    }
}
