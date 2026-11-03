using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The no-gun chain's gun search (ai.md §4.1; ruling "The no-gun chain").</summary>
public class GunSearchTests
{
    [Fact]
    public void The_roll_is_made_once_per_combat_on_the_ai_s_own_generator()
    {
        var search = new GunSearch(new Random(1));
        bool first = search.Roll(30);
        for (int i = 0; i < 20; i++) Assert.Equal(first, search.Roll(30));
        int wins = 0;
        for (int i = 0; i < 1000; i++)
        {
            search.Reset();
            if (search.Roll(30)) wins++;
        }
        Assert.InRange(wins, 300 - 58, 300 + 58);   // 4 σ of 1000 × 0.3
        search.Reset();
        Assert.False(search.Roll(0));
        search.Reset();
        Assert.True(search.Roll(100));
    }

    /// <summary>An unarmed guard at the origin and pistols lying at the given distances along +X (landed).</summary>
    private static (CombatDriver D, Fighter Guard, List<WorldItem> Items) Guns(params (float At, int Magazine)[] guns)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var guard = d.Add(Vector3.Zero, 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        var items = guns.Select(g => d.World.AddItem(new Weapon(WeaponClasses.Pistol(), g.Magazine), new Vector3(g.At, 2, 0))).ToList();
        d.Run(30);
        Assert.All(items, i => Assert.True(i.Landed));
        return (d, guard, items);
    }

    [Fact]
    public void Find_takes_the_nearest_usable_gun_within_200_and_skips_claimed_empty_and_far_ones()
    {
        var (d, guard, items) = Guns((50, 10), (80, 0), (120, 10), (250, 10), (10, 10));
        Assert.Same(items[4], GunSearch.Find(d.World, guard, null, _ => false));               // 10 units: counted (ruling: no 30 floor)
        Assert.Same(items[0], GunSearch.Find(d.World, guard, null, i => i == items[4]));      // claimed by another
        Assert.Same(items[2], GunSearch.Find(d.World, guard, null, i => i == items[4] || i == items[0]));   // 80 is empty, no spares
        guard.Inventory.Clips = 1;
        Assert.Same(items[1], GunSearch.Find(d.World, guard, null, i => i == items[4] || i == items[0]));   // now it can reload it
        Assert.Null(GunSearch.Find(d.World, guard, null, i => i != items[3]));                // only the one at 250 left: too far
        // By route: a path distance longer than the line decides.
        Assert.Same(items[2], GunSearch.Find(d.World, guard, (_, to, _) => to.X < 100 ? 500f : to.X, _ => false));
    }

    [Fact]
    public void Run_pickup_is_rolled_once_per_item()
    {
        var (_, _, items) = Guns((50, 10), (60, 10));
        var search = new GunSearch(new Random(3));
        Assert.True(search.RunPickup(items[0], 100));
        Assert.False(search.RunPickup(items[0], 100));   // rolled already
        Assert.False(search.RunPickup(items[1], 0));
        Assert.False(search.RunPickup(items[1], 100));   // rolled (and lost) already
    }
}
