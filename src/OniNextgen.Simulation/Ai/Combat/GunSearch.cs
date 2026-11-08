using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The no-gun chain's search (ai.md §4.1 [L]; ruling "The no-gun chain"): GoForGunChance rolled once per combat on the
/// AI's own generator; the nearest usable weapon lying in the world (landed, not gone, not claimed by another AI, not
/// empty unless this AI has a spare of its kind, never a BarabbasWeapon) within <see cref="SearchRadius"/> units by
/// route (straight without navigation; ties: the nearer by line, then the lower id); RunPickupChance rolled once per
/// item that comes into reach while it runs. The weapons nearer than ai.md's 30 count too (ruling).
/// </summary>
public sealed partial class GunSearch(Random random)
{
    public const float SearchRadius = 200;

    /// <summary>A run for a gun that has not got it after this many ticks is given up (ours).</summary>
    public const int GiveUpTicks = 600;

    private readonly HashSet<int> _runRolled = new();

    /// <summary>This combat's GoForGunChance roll (null: not rolled yet).</summary>
    public bool? Rolled { get; private set; }

    /// <summary>The weapon it runs for (null: none); <see cref="Since"/>: the world tick the run began.</summary>
    public WorldItem? Item { get; private set; }
    public int Since { get; private set; }

    public bool Roll(int chance)
    {
        Rolled ??= random.Next(100) < chance;
        return Rolled.Value;
    }

    public void Take(WorldItem item, int tick) => (Item, Since) = (item, tick);
    public void Drop() => Item = null;

    public void Reset()
    {
        Rolled = null;
        Item = null;
    }

    public bool RunPickup(WorldItem item, int chance) => _runRolled.Add(item.Id) && random.Next(100) < chance;

    public static bool Usable(Fighter self, Weapon weapon) =>
        (weapon.Class.Data.Flags & WeaponFlags.BarabbasWeapon) == 0
        && (!weapon.Empty || weapon.CanReload(self.Inventory.Spares(weapon.Class.UsesCells)));

    public static WorldItem? Find(CombatWorld world, Fighter self, Func<Vector3, Vector3, float, float?>? pathDistance,
        Func<WorldItem, bool> claimed)
    {
        WorldItem? best = null;
        float bestPath = float.MaxValue, bestLine = float.MaxValue;
        foreach (var item in world.Items)
        {
            if (item.Weapon is not { } weapon || item.Gone || !item.Landed || claimed(item) || !Usable(self, weapon)) continue;
            var at = Pickups.HandlePoint(item);
            float line = Vector3.Distance(self.Position, at);
            if (line > SearchRadius) continue;
            float? path = pathDistance is null ? line : pathDistance(self.Position, at, SearchRadius);
            if (path is not { } p || p > SearchRadius) continue;
            if (p > bestPath || p == bestPath && (line > bestLine || line == bestLine && item.Id > best!.Id)) continue;
            (best, bestPath, bestLine) = (item, p, line);
        }
        return best;
    }

    public void Hash(StateHasher h)
    {
        h.Add(Rolled is null ? -1 : Rolled.Value ? 1 : 0);
        h.Add(Item?.Id ?? -1);
        h.Add(Since);
        h.Add(_runRolled.Count);
        foreach (int id in _runRolled.Order()) h.Add(id);
    }
}
