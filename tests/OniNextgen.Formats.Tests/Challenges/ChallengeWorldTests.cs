using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>A challenge world (challenge spec §1, §2): a level world without BSL, Konoko at the file's start, its items lying, the director in it.</summary>
public class ChallengeWorldTests
{
    [Fact]
    public void A_challenge_world_starts_her_at_the_player_start_without_scripts()
    {
        var level = ChallengeWorlds.Parse(ChallengeWorlds.Room);
        var world = ChallengeWorlds.World(level);
        var her = world.Player!;
        Assert.True(Vector3.Distance(new Vector3(0, 0, 120), her.Position) < 0.01f);
        Assert.Equal(MathF.PI, her.Facing, 3);
        Assert.Equal(Teams.Konoko, her.Team);
        Assert.Empty(world.Scripts.Tasks);
        Assert.Same(level, world.Challenge!.Level);
        Assert.Contains(world.Systems, s => ReferenceEquals(s, world.Challenge));
        Assert.True(world.Nav.Available);
    }

    [Fact]
    public void The_files_items_lie_where_it_puts_them()
    {
        var level = ChallengeWorlds.Parse(ChallengeWorlds.Room.Replace("restock ammo at=-2,0.3,10", "item weapon pistol at=0,0.3,8\nitem hypo at=1,0.3,8"));
        var world = ChallengeWorlds.World(level, WeaponClasses.Armory());
        Assert.Contains(world.Combat.Items, i => i.Weapon?.Class.Name == "pistol" && MathF.Abs(i.Position.Z - 80) < 1);
        Assert.Contains(world.Combat.Items, i => i.PowerUp == PowerUpKind.Hypo);
    }

    [Fact]
    public void A_story_level_has_no_director()
    {
        var world = LevelWorlds.Box();
        Assert.Null(world.Challenge);
        Assert.DoesNotContain(world.Systems, s => s is ChallengeDirector);
    }

    [Fact]
    public void A_run_time_placement_spawns_as_ai2_spawn_would()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room), WeaponClasses.Armory());
        var placement = SpawnTests.Placement(500, "guest") with { Weapon = "pistol", AmmoPercentage = 100, Scripts = CharacterScripts.None };
        var c = world.Characters.SpawnPlacement(placement)!;
        Assert.Equal("guest", c.Name);
        Assert.Equal(Teams.Syndicate, c.Fighter.Team);
        Assert.Equal("pistol", c.Fighter.Weapon?.Class.Name);
        Assert.IsType<ScriptedBrain>(c.Brain);
        Assert.Same(c, world.Characters.Find(OniNextgen.Scripting.BslValue.Of("guest")));
    }
}
