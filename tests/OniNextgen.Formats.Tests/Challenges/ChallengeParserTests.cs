using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The challenge level file (docs/formats/challenge-levels.md; challenge spec §1, §2): good input, and bad input named by file and line.</summary>
public class ChallengeParserTests
{
    // Lines: 1 name, 2 number, 3 host, 4 sky, 5 floor, 6 box, 7-9 lights, 10-11 spawn points, 12 player_start,
    // 13-14 items, 15 restock, 16 wave 1, 17-18 its enemies, 19 pause, 20 wave 2, 21 its enemy.
    private const string Valid = """
        name test
        number 90
        host 1
        sky 0.1,0.2,0.3
        floor at=0,-1,0 size=10,1,10 tex=FLOOR uv=0.25
        box at=2,0,2 size=1,1,1 tex=CRATE_A1
        light ambient color=0.5,0.5,0.5
        light point at=0,5,0 color=1,0.9,0.8 range=12
        light sun dir=0,-2,0 color=0.2,0.2,0.2
        spawn north at=0,0,-4 facing=0
        spawn east at=4,0,0 facing=270
        player_start at=0,0,4 facing=180
        item weapon w1_tap at=1,0.5,3
        item hypo at=-1,0.5,3
        restock ammo at=0,0.5,2
        wave 1
          spawn a class=thug_wh_1 at=north
          spawn b class=comguy_1 at=east weapon=w1_tap combat=2 melee=4 health=50
          pause 2.5
        wave 2
          spawn c class=muro_generic at=north hypo=yes weapon=none
        """;

    [Fact]
    public void A_small_room_parses_with_its_waves_in_Oni_units()
    {
        var level = ChallengeParser.Parse(Valid, "test.level");
        Assert.Equal(("test", 90, 1), (level.Name, level.Number, level.HostLevel));
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), level.Sky);
        Assert.Null(level.Fog);
        var floor = level.Shapes[0];
        Assert.Equal((ChallengeShapeKind.Floor, new Vector3(0, -10, 0), new Vector3(100, 10, 100), "FLOOR", 0.25f),
            (floor.Kind, floor.At, floor.Size, floor.Texture, floor.UvScale));
        Assert.Equal((new Vector3(-50, -10, -50), new Vector3(50, 0, 50)), (floor.Min, floor.Max));
        Assert.Equal(0.5f, level.Shapes[1].UvScale);   // the default
        Assert.Equal(0f, level.FloorTop);
        Assert.Equal(new[] { ChallengeLightKind.Ambient, ChallengeLightKind.Point, ChallengeLightKind.Sun }, level.Lights.Select(l => l.Kind));
        Assert.Equal(120f, level.Lights[1].Range);
        Assert.Equal(new Vector3(0, -1, 0), level.Lights[2].Direction);   // normalised
        Assert.Equal(new[] { "north", "east" }, level.SpawnPoints.Select(p => p.Name));
        Assert.Equal((new Vector3(40, 0, 0), 270f), (level.SpawnPoint("east").At, level.SpawnPoint("east").FacingDegrees));
        Assert.Equal((new Vector3(0, 0, 40), 180f), (level.PlayerStart.At, level.PlayerStart.FacingDegrees));
        Assert.Equal((ChallengeItemKind.Weapon, "w1_tap", new Vector3(10, 5, 30)), (level.Items[0].Kind, level.Items[0].Weapon, level.Items[0].At));
        Assert.Equal(ChallengeItemKind.Hypo, level.Items[1].Kind);
        Assert.Equal(ChallengeItemKind.Ammo, Assert.Single(level.Restock).Kind);
        Assert.Equal(2, level.Waves.Count);
        var first = level.Waves[0];
        Assert.Equal((1, 150, 16), (first.Number, first.PauseTicks, first.Line));
        Assert.Equal(new[] { "a", "b" }, first.Enemies.Select(e => e.Name));
        Assert.True(first.Enemies[0].Hypo);   // none marked: the first carries it
        Assert.False(first.Enemies[1].Hypo);
        var b = first.Enemies[1];
        Assert.Equal(("comguy_1", "east", "w1_tap", 2, 4, 50, 18), (b.ClassName, b.SpawnPoint, b.Weapon, b.CombatId, b.MeleeId, b.ExtraHealth, b.Line));
        var c = Assert.Single(level.Waves[1].Enemies);
        Assert.Equal((true, (string?)null, (int?)null, ChallengeLevel.DefaultPauseTicks), (c.Hypo, c.Weapon, c.CombatId, level.Waves[1].PauseTicks));
    }

    [Theory]
    [InlineData("number 90", "number 12", 2, "story level")]
    [InlineData("size=1,1,1", "size=1,1", 6, "is not x,y,z")]
    [InlineData("tex=CRATE_A1", "tex=CRATE-A1", 6, "is not a name")]
    [InlineData("tex=CRATE_A1", "tex=CRATE_A1 colour=1,1,1", 6, "unknown attribute colour=")]
    [InlineData("spawn c class=muro_generic at=north", "spawn c class=muro_generic at=south", 21, "no spawn point 'south'")]
    [InlineData("wave 2", "wave 3", 20, "out of order")]
    [InlineData("host 1", "door at=0,0,0", 3, "unknown statement 'door'")]
    [InlineData("spawn east at=4,0,0 facing=270", "spawn north at=4,0,0 facing=270", 11, "defined twice")]
    [InlineData("player_start at=0,0,4 facing=180", "# no start", 21, "no player_start")]
    [InlineData("range=12", "range=0", 8, "range must be positive")]
    public void Errors_name_the_file_and_line(string from, string to, int line, string fragment)
    {
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(Valid.Replace(from, to), "test.level"));
        Assert.Equal(("test.level", line), (e.File, e.Line));
        Assert.Contains(fragment, e.Message);
        Assert.StartsWith($"test.level line {line}: ", e.Message);
    }

    [Fact]
    public void Two_hypo_carriers_in_a_wave_are_an_error_at_the_second()
    {
        string text = Valid.Replace("spawn a class=thug_wh_1 at=north", "spawn a class=thug_wh_1 at=north hypo=yes")
            .Replace("combat=2", "combat=2 hypo=yes");
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(text, "test.level"));
        Assert.Equal(18, e.Line);
        Assert.Contains("second hypo carrier (a carries it)", e.Message);
    }

    [Fact]
    public void Only_wave_spawn_and_pause_lines_may_follow_the_first_wave()
    {
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(Valid + "\nitem ammo at=0,0,0", "test.level"));
        Assert.Equal(22, e.Line);
        Assert.Contains("after the waves began", e.Message);
    }

    [Fact]
    public void A_wave_without_enemies_is_an_error_at_its_line()
    {
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(Valid + "\nwave 3", "test.level"));
        Assert.Equal(22, e.Line);
        Assert.Contains("wave 3 has no enemies", e.Message);
    }
}
