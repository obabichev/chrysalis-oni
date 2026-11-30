using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>Challenge spec §2: enemies hunt her, a stuck one is re-spawned so a wave never hangs, spawns avoid her sight, the state is fingerprinted and a restart starts afresh.</summary>
public class ChallengeHuntTests
{
    private static void Advance(LevelWorld world, int tick)
    {
        while (world.Tick < tick) world.Step();
    }

    private static Vector2 Flat(Fighter f) => f.Ground;

    [Fact]
    public void Each_enemy_is_hostile_and_forced_onto_her()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        Advance(world, ChallengeDirector.StartTicks + 1);
        foreach (var e in world.Challenge!.Enemies)
        {
            var brain = Assert.IsType<ScriptedBrain>(e.Character!.Brain);
            Assert.Same(world.Player, brain.Ai.Forced);
            Assert.True(Teams.Hostile(e.Character.Fighter.Team, world.Player!.Team));
        }
    }

    [Fact]
    public void An_enemy_that_never_comes_near_her_is_moved_to_the_nearest_free_point_after_30_seconds()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        world.AllPassive = true;   // they stand where they spawned, 12 m from her
        var d = world.Challenge!;
        Advance(world, ChallengeDirector.StartTicks + 1);
        int health = d.Enemies[0].Character!.Fighter.Health;
        Advance(world, ChallengeDirector.StartTicks + ChallengeDirector.StuckTicks - 1);
        Assert.Equal(0, d.Respawns);
        world.Step();
        Assert.Equal(2, d.Respawns);
        // a (north) goes to the nearest free point to her: east is b's, so west; then b (east) to north, free now.
        Assert.True(Vector2.Distance(new Vector2(-120, 0), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f);
        Assert.True(Vector2.Distance(new Vector2(0, -120), Flat(d.Enemies[1].Character!.Fighter)) < 0.01f);
        Assert.Equal((1, 1), (d.Enemies[0].Respawns, d.Enemies[1].Respawns));
        Assert.Equal(health, d.Enemies[0].Character!.Fighter.Health);
        Assert.Equal("a", d.Enemies[0].Character!.Name);
        Assert.Equal(2, d.Alive);
    }

    [Fact]
    public void An_enemy_near_her_is_never_moved()
    {
        // A second point 10 m from "near", so the stuck rule has somewhere to send them: only the near rule keeps them put.
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Close.Replace("spawn near at=0,0,2", "spawn near at=0,0,2\nspawn far at=0,0,-8")));
        world.AllPassive = true;
        Advance(world, ChallengeDirector.StartTicks + 2 * ChallengeDirector.StuckTicks);
        Assert.Equal(0, world.Challenge!.Respawns);
    }

    [Fact]
    public void A_fallen_enemy_is_moved_back_at_once()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        world.AllPassive = true;
        var d = world.Challenge!;
        Advance(world, ChallengeDirector.StartTicks + 1);
        var a = d.Enemies[0].Character!.Fighter;
        a.Controller.Teleport(new Vector3(0, -80, -120));
        a.Moved();
        world.Step();
        Assert.Equal(1, d.Respawns);
        Assert.True(Vector2.Distance(new Vector2(-120, 0), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f);   // east is b's
    }

    [Fact]
    public void A_point_she_can_see_gives_way_to_the_nearest_one_she_cannot()
    {
        // A wall east of her hides the east point (12, 0); north stays in plain sight.
        string text = ChallengeWorlds.Room.Replace("light ambient", "wall at=8,0,1 size=1,5,10 tex=WALL\nlight ambient")
            .Replace("spawn b class=konoko_generic at=east", "spawn b class=konoko_generic at=west");
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(text));
        Advance(world, ChallengeDirector.StartTicks + 1);
        var d = world.Challenge!;
        Assert.True(Vector2.Distance(new Vector2(120, 0), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f);    // a: north → east
        Assert.True(Vector2.Distance(new Vector2(-120, 0), Flat(d.Enemies[1].Character!.Fighter)) < 0.01f);  // b: every hidden point taken → its own
    }

    [Theory]
    [InlineData("weapon=pistol", 0, -120)]   // armed: north, in her line of fire (a hidden point would stall its gun again)
    [InlineData("", -120, 0)]                // unarmed: west, the nearest point she cannot see
    public void A_stuck_gunman_comes_back_where_it_can_shoot_her(string weapon, float x, float z)
    {
        // Walls east and west of her hide those points; north stays in plain sight.
        string text = ChallengeWorlds.Room
            .Replace("light ambient", "wall at=8,0,1 size=1,5,10 tex=WALL\nwall at=-8,0,1 size=1,5,10 tex=WALL\nlight ambient")
            .Replace("spawn a class=konoko_generic at=north hypo=yes", $"spawn a class=konoko_generic at=east hypo=yes {weapon}")
            .Replace("  spawn b class=konoko_generic at=east\n", "");
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(text), WeaponClasses.Armory());
        world.AllPassive = true;   // it stands, and never fires, where it spawned
        var d = world.Challenge!;
        Advance(world, ChallengeDirector.StartTicks + 1);
        Assert.True(Vector2.Distance(new Vector2(120, 0), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f);
        Advance(world, ChallengeDirector.StartTicks + ChallengeDirector.StuckTicks + 1);
        Assert.Equal(1, d.Respawns);
        Assert.True(Vector2.Distance(new Vector2(x, z), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f, $"{Flat(d.Enemies[0].Character!.Fighter)}");
    }

    [Fact]
    public void Two_runs_agree_tick_by_tick_and_the_director_is_in_the_fingerprint()
    {
        var data = ChallengeWorlds.Data(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        var a = ChallengeWorlds.World(data);
        var b = ChallengeWorlds.World(data);
        var before = new StateHasher();
        a.Challenge!.Hash(before);
        for (int i = 0; i < 600; i++)
        {
            a.Step();
            b.Step();
            Assert.Equal(a.StateHash(), b.StateHash());
        }
        var after = new StateHasher();
        a.Challenge.Hash(after);
        Assert.NotEqual(before.Value, after.Value);
        Assert.Contains(a.Systems, s => ReferenceEquals(s, a.Challenge));   // StateHash adds every system's Hash
    }

    [Fact]
    public void A_restart_mid_wave_starts_again_at_wave_one_with_the_first_runs_fingerprints()
    {
        var data = ChallengeWorlds.Data(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        var first = ChallengeWorlds.World(data);
        var hashes = new List<ulong>();
        for (int i = 0; i < 400; i++)
        {
            first.Step();
            hashes.Add(first.StateHash());
        }
        Assert.Equal(ChallengePhase.Fighting, first.Challenge!.Phase);
        var again = ChallengeWorlds.World(data);   // the pause menu's Restart: a new world over the same level data
        Assert.Equal((ChallengePhase.Starting, 0, 0), (again.Challenge!.Phase, again.Challenge.Wave, again.Challenge.Kills));
        for (int i = 0; i < 400; i++)
        {
            again.Step();
            Assert.Equal(hashes[i], again.StateHash());
        }
    }
}
