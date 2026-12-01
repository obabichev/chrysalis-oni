using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>What a challenge's LevelData holds (challenge spec §1, §2) and how a class missing in the data is stood in for.</summary>
public class ChallengeDataTests
{
    private const string Room = """
        name data
        number 91
        floor at=0,-1,0 size=10,1,10 tex=F
        spawn north at=0,0,-4
        player_start at=1,0,4 facing=180
        item weapon pistol at=0,0.5,3 facing=90
        item cell at=1,0.5,3
        item hypo at=2,0.5,3
        wave 1
          spawn a class=striker_med_9 at=north
          spawn b class=konoko_generic at=north
        """;

    [Fact]
    public void Substitute_picks_the_same_kind_first_then_the_family()
    {
        var available = new[] { "striker_easy_1", "striker_med_2", "striker_med_1", "TCTF_lite_1", "konoko_generic" };
        Assert.Equal("striker_med_1", ChallengeClasses.Substitute("striker_med_9", available));
        Assert.Equal("striker_easy_1", ChallengeClasses.Substitute("striker_super_1", available));
        Assert.Equal("TCTF_lite_1", ChallengeClasses.Substitute("TCTF_lite_blackops_1", available));
        Assert.Null(ChallengeClasses.Substitute("muro_generic", available));
    }

    [Fact]
    public void A_missing_class_is_stood_in_for_with_a_log_line()
    {
        var log = new List<string>();
        var level = ChallengeClasses.Resolve(ChallengeParser.Parse(Room, "data.level"), new[] { "striker_med_1", "konoko_generic" }, log.Add);
        Assert.Equal("striker_med_1", level.Waves[0].Enemies[0].ClassName);
        Assert.Contains(log, l => l.Contains("striker_med_9") && l.Contains("striker_med_1") && l.Contains("line 10"));
    }

    [Fact]
    public void A_class_with_no_stand_in_fails_naming_its_line()
    {
        var e = Assert.Throws<ChallengeFormatException>(() =>
            ChallengeClasses.Resolve(ChallengeParser.Parse(Room, "data.level"), new[] { "konoko_generic" }, _ => { }));
        Assert.Equal(10, e.Line);
        Assert.Contains("striker_med_9", e.Message);
    }

    [Fact]
    public void The_level_data_places_her_and_the_items_and_carries_the_challenge()
    {
        var level = ChallengeParser.Parse(Room, "data.level");
        var geometry = ChallengeRoomBuilder.Build(level, new Dictionary<string, Texture>(), _ => { });
        var data = ChallengeData.Create(level, geometry, new ChallengeAssets
        {
            Setups = new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko },
        });
        Assert.Equal((91, "data"), (data.Number, data.Name));
        Assert.Same(level, data.Challenge);
        Assert.Same(geometry, data.Level);
        Assert.Null(data.Scripts);
        var player = Assert.Single(data.Placements);
        Assert.True(player.IsPlayer);
        Assert.Equal((ChallengeLevel.PlayerClass, new Vector3(10, 0, 40), 180f, CharacterTeam.Konoko),
            (player.ClassName, player.Position, player.FacingDegrees, player.Team));
        var weapon = Assert.Single(data.Weapons);
        Assert.Equal(("pistol", new Vector3(0, 5, 30), 90f), (weapon.WeaponClass, weapon.Position, weapon.Rotation.Y));
        Assert.Equal(new[] { PowerUpKind.EnergyCell, PowerUpKind.Hypo }, data.PowerUps.Select(p => p.Kind));
        Assert.Null(data.Player);   // no CombatClass for her in a unit test; the world spawns her from Setups
    }
}
