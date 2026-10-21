using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class SparringRosterTests
{
    [Fact]
    public void The_class_list_starts_after_the_players_class_and_wraps_both_ways()
    {
        var roster = new SparringRoster(new[] { "konoko_generic", "striker_easy_1", "comguy_1" }, playerClass: "konoko_generic");
        Assert.Equal("striker_easy_1", roster.Selected);
        roster.Next(1);
        Assert.Equal("comguy_1", roster.Selected);
        roster.Next(1);
        Assert.Equal("konoko_generic", roster.Selected);   // the player's class can be a partner too
        roster.Next(-2);
        Assert.Equal("striker_easy_1", roster.Selected);
        Assert.True(roster.Select("comguy_1"));
        Assert.False(roster.Select("nobody"));
        Assert.Null(new SparringRoster(Array.Empty<string>()).Selected);
    }

    [Fact]
    public void Settings_clamp_the_aggression_and_each_partner_gets_its_own_seed()
    {
        var roster = new SparringRoster(new[] { "a" });
        roster.SetAggression(1.4f);
        Assert.Equal(1f, roster.Settings.Aggression);
        roster.SetAggression(-0.2f);
        Assert.Equal(0f, roster.Settings.Aggression);
        roster.SetPassive(true);
        var first = roster.NextSettings();
        var second = roster.NextSettings();
        Assert.True(first.Passive && second.Passive);
        Assert.NotEqual(first.Seed, second.Seed);
    }

    [Fact]
    public void The_weapon_list_starts_with_none_and_cycles_through_the_class_weapon()
    {
        var roster = new SparringRoster(new[] { "a" }, weapons: new[] { "w1_tap", "w3_phr" });
        Assert.Equal(new[] { "none", "w1_tap", "w3_phr" }, roster.Weapons);
        Assert.Null(roster.Settings.Weapon);                 // the class's own placement weapon, else unarmed
        roster.NextWeapon(1);
        Assert.Equal("none", roster.Settings.Weapon);
        roster.NextWeapon(2);
        Assert.Equal("w3_phr", roster.Settings.Weapon);
        roster.NextWeapon(1);
        Assert.Null(roster.Settings.Weapon);                 // wraps back to the class's weapon
        roster.NextWeapon(-1);
        Assert.Equal("w3_phr", roster.Settings.Weapon);
        Assert.True(roster.SetWeapon("w1_tap"));
        Assert.Equal("w1_tap", roster.NextSettings().Weapon);
        Assert.False(roster.SetWeapon("w99_none"));
        Assert.Equal("w1_tap", roster.Settings.Weapon);
        Assert.True(roster.SetWeapon(null));
        Assert.Null(roster.Settings.Weapon);
        Assert.Equal(new[] { "none" }, new SparringRoster(new[] { "a" }).Weapons);
    }

    [Fact]
    public void A_partner_spawns_in_front_of_the_player_or_where_there_is_room()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        AssertNear(new Vector3(0, 0, 25), SparringRoster.SpawnPoint(d.World, k));

        var walled = new CombatDriver(BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 10), new Vector3(50, 40, 40)));
        var w = walled.Add(Vector3.Zero, 0);
        AssertNear(new Vector3(25, 0, 0), SparringRoster.SpawnPoint(walled.World, w));     // her left (+X)

        d.Add(new Vector3(0, 0, 25), 0);                                                     // someone already stands there
        AssertNear(new Vector3(25, 0, 0), SparringRoster.SpawnPoint(d.World, k));

        var boxed = new CombatDriver(new BoxCollisionWorld().Add(new Vector3(-5, -10, -5), new Vector3(5, 0, 5)));
        var b = boxed.Add(Vector3.Zero, 0);
        Assert.Null(SparringRoster.SpawnPoint(boxed.World, b));                              // no floor anywhere near
    }

    [Fact]
    public void A_partner_never_spawns_behind_a_wall_or_across_a_pit()
    {
        // A thin wall 15 units ahead: the front spot (z 25) lies beyond it, so she gets her left instead.
        var wall = new CombatDriver(BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 15), new Vector3(50, 40, 16)));
        var w = wall.Add(Vector3.Zero, 0);
        AssertNear(new Vector3(25, 0, 0), SparringRoster.SpawnPoint(wall.World, w));

        // Walled in on all four sides: no spot at all.
        var cell = BoxCollisionWorld.Flat()
            .Add(new Vector3(-50, 0, 8), new Vector3(50, 40, 9)).Add(new Vector3(-50, 0, -9), new Vector3(50, 40, -8))
            .Add(new Vector3(8, 0, -50), new Vector3(9, 40, 50)).Add(new Vector3(-9, 0, -50), new Vector3(-8, 40, 50));
        var c = new CombatDriver(cell);
        Assert.Null(SparringRoster.SpawnPoint(c.World, c.Add(Vector3.Zero, 0)));

        // A ledge: floor only behind her (z <= 5), 3 m below it everywhere else.
        var ledge = new BoxCollisionWorld()
            .Add(new Vector3(-100, -10, -100), new Vector3(100, 0, 5)).Add(new Vector3(-100, -40, 5), new Vector3(100, -30, 100));
        var l = new CombatDriver(ledge);
        var spot = SparringRoster.SpawnPoint(l.World, l.Add(Vector3.Zero, 0));
        Assert.True(spot is { } p && p.Y == 0 && p.Z <= 5, $"got {spot}");
    }

    private static void AssertNear(Vector3 expected, Vector3? actual) =>
        Assert.True(actual is { } a && Vector3.Distance(expected, a) < 1e-3f, $"expected {expected}, got {actual}");

    [Fact]
    public void Clearing_partners_takes_only_spawned_sparring_partners_not_the_player_or_script_characters()
    {
        var (world, walker, _) = PathFollowerTests.World(new[] { PathFollowerTests.Flag(1, 0, 50) }, Array.Empty<OniNextgen.Formats.Templates.PatrolPath>());
        var player = world.Player!;
        var partner = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, 30), 0, new SparringBrain(new SparringSettings()));
        var second = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(30, 0, 0), 0, new SparringBrain(new SparringSettings()));
        walker.Brain = new SparringBrain(new SparringSettings());   // a script character with a fight brain stays too
        Assert.Equal(new[] { partner, second },
            SparringRoster.Partners(world.Combat.Fighters, player, f => world.Characters.Of(f) is not null));
    }
}

