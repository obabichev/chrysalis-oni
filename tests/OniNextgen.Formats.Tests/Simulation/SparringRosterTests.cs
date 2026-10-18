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

    private static void AssertNear(Vector3 expected, Vector3? actual) =>
        Assert.True(actual is { } a && Vector3.Distance(expected, a) < 1e-3f, $"expected {expected}, got {actual}");
}
