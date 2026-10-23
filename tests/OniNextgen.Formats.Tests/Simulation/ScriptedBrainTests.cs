using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Path's states, the body of the AI (perception decides whom it fights), the path commands (scripted-characters.md §6.1, §16; spec §7.3, §7.15).</summary>
public class ScriptedBrainTests
{
    /// <summary>Flags 4 and 5 are 100 units behind and in front of a walker standing on flag 1 (which faces +X).</summary>
    private static readonly FlagObject[] Flags =
        { Flag(1, 0, 50, facing: 90), Flag(2, 0, 120), Flag(3, 0, 2000), Flag(4, -100, 50), Flag(5, 100, 50) };

    /// <summary>The job: guard flag 1 (where the walker stands) for ever.</summary>
    private static readonly PatrolPath Job = Path("job", 5, new PathPoint(P.Guard, Flag: 1, Frames: 0));

    /// <summary>An errand: run to flag 2, then the path ends.</summary>
    private static readonly PatrolPath Errand = Path("errand", 6, Mode(PathMovementMode.Run), new PathPoint(P.MoveToFlag, Flag: 2));

    private static (LevelWorld World, ScriptCharacter Walker, ScriptedBrain Brain) Patroller(CharacterTeam team = CharacterTeam.TCTF,
        BoxCollisionWorld? collision = null, params PatrolPath[] extra)
    {
        var (world, walker, _) = World(Flags, new[] { Job, Errand }.Concat(extra).ToList(), collision: collision,
            job: CharacterJob.Patrol, patrolId: 5, team: team);
        return (world, walker, Assert.IsType<ScriptedBrain>(walker.Brain));
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static void RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit && !done(); i++) world.Step();
        Assert.True(done(), $"condition not reached in {limit} ticks");
    }

    [Fact]
    public void A_created_ai_starts_its_patrol_job_and_one_without_a_job_is_idle()
    {
        var (world, walker, brain) = Patroller();
        Assert.Same(Job, brain.Job);
        Assert.Same(Job, brain.Current!.Path);
        Assert.True(brain.OnJob);
        world.Step();
        Assert.Equal("path job #0", brain.Activity);

        var (_, idle, _) = World(Flags, new[] { Job });
        var idleBrain = Assert.IsType<ScriptedBrain>(idle.Brain);
        Assert.Null(idleBrain.Job);
        Assert.Null(idleBrain.Current);
        Assert.IsType<PlayerBrain>(walker.Fighter.World.Fighters[0].Brain);   // the player keeps her own brain
    }

    [Fact]
    public void Ai2_dopath_replaces_the_state_and_a_finished_errand_returns_to_the_job()
    {
        var (world, _, brain) = Patroller();
        world.Scripts.Execute("ai2_dopath walker errand");
        Assert.Same(Errand, brain.Current!.Path);
        Assert.False(brain.OnJob);
        Assert.Same(Job, brain.Job);

        RunUntil(world, () => brain.Current?.Path == Job);
        Assert.True(brain.OnJob);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_setjobstate_makes_the_errand_the_job_and_a_finished_job_leaves_it_idle()
    {
        var (world, walker, brain) = Patroller();
        world.Scripts.Execute("ai2_dopath walker errand");
        world.Scripts.Execute("ai2_setjobstate walker");
        Assert.Same(Errand, brain.Job);
        Assert.True(brain.OnJob);

        RunUntil(world, () => brain.Current is null);
        Assert.Equal("idle", brain.Activity);
        Assert.InRange(Vector2.Distance(walker.Fighter.Ground, new Vector2(0, 120)), 0, 12);   // it stays where the path ended
    }

    [Fact]
    public void A_passive_ai_refuses_ai2_dopath_and_halts_until_released()
    {
        var (world, walker, brain) = Patroller();
        world.Scripts.Execute("ai2_passive walker 1");
        world.Scripts.Execute("ai2_dopath walker errand");
        Assert.Same(Job, brain.Current!.Path);   // refused, with a warning
        Assert.Contains(world.Log.Diagnostics, d => d.Message.Contains("walker is passive"));

        world.Scripts.Execute("ai2_passive walker 0");
        world.Scripts.Execute("ai2_dopath walker errand");
        world.Scripts.Execute("chr_neutral walker 1");   // chr_neutral and chr_freeze are ai2_passive's other names
        var at = walker.Fighter.Position;
        Run(world, 60);
        Assert.Equal(at, walker.Fighter.Position);
        Assert.Equal("passive", brain.Activity);

        world.Scripts.Execute("chr_freeze walker 0");
        Run(world, 60);
        Assert.True(walker.Fighter.Position.Z > at.Z + 5);

        world.Scripts.Execute("ai2_allpassive 1");
        Assert.True(world.AllPassive);
        world.Step();
        Assert.Equal("passive", brain.Activity);
        world.Scripts.Execute("ai2_allpassive 0");
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void It_does_not_fight_a_hostile_it_has_not_perceived()
    {
        // A Syndicate guard facing +X; Konoko stands still 100 units behind it: unseen, unheard. In front of it she is seen.
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 4");
        Run(world, 600);
        Assert.False(brain.Fighting);
        Assert.Equal(AiState.Job, brain.State);
        Assert.Equal(AiAwareness.Unaware, brain.Awareness);
        Assert.Null(brain.Ai.Knowledge.Top);
        Assert.Equal("path job #0", brain.Activity);

        world.Scripts.Execute("chr_teleport 0 5");
        RunUntil(world, () => brain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("fight konoko", brain.Activity);
        Assert.Equal(AiAwareness.Alerted, brain.Awareness);
        Assert.Equal(ContactKind.Sight, brain.Ai.Knowledge.Top!.Kind);
    }

    [Fact]
    public void It_does_not_see_a_hostile_behind_a_shut_door_until_the_door_opens()
    {
        // The same guard and Konoko 100 units in front of it, a shut door (a solid piece) across the line between them.
        var door = new PieceKey(PieceKind.Door, 7001);
        var collision = BoxCollisionWorld.Flat().AddPiece(door, new Box(new Vector3(60, 0, -100), new Vector3(62, 60, 200)));
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate, collision);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 5");
        Run(world, 300);
        Assert.False(brain.Fighting);
        Assert.Equal("path job #0", brain.Activity);

        collision.SetPiece(door, false, false);   // the door opens
        RunUntil(world, () => brain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("fight konoko", brain.Activity);
    }

    [Fact]
    public void Ai2_makeignoreplayer_and_a_lock_in_point_keep_it_from_fighting_the_player()
    {
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate);
        world.Scripts.Execute("ai2_makeignoreplayer walker 1");
        Run(world, 30);
        Assert.False(brain.Fighting);
        Assert.Equal("path job #0", brain.Activity);

        var locked = Path("locked", 7, new PathPoint(P.IgnorePlayer, Value: 1), new PathPoint(P.Guard, Flag: 1, Frames: 0));
        var (world2, _, brain2) = Patroller(CharacterTeam.Syndicate, extra: locked);
        world2.Scripts.Execute("ai2_dopath walker locked");
        Run(world2, 30);
        Assert.False(brain2.Fighting);
        Assert.True(brain2.Current!.LockedIn);
    }

    [Fact]
    public void Ai2_attack_forces_a_target_until_it_dies()
    {
        // The TCTF walker and a friendly Konoko-team "pal" 1000 units away: no fight, until ai2_attack forces one (a
        // forced contact: whatever the team and distance).
        var pal = SpawnTests.Placement(3, "pal", x: 1000, team: CharacterTeam.Konoko);
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn walker\nai2_spawn pal\n}" },
            placements: new[] { LevelWorlds.Player(), walker, pal }));
        world.Start();
        var brain = Assert.IsType<ScriptedBrain>(world.Characters.Find(BslValue.Of("walker"))!.Brain);
        world.Step();
        Assert.False(brain.Fighting);

        world.Scripts.Execute("ai2_attack walker pal");
        world.Step();
        Assert.Equal("fight pal", brain.Activity);

        world.Scripts.Execute("chr_set_health pal 0");
        world.Step();
        Assert.Null(brain.ForcedTarget);
        Assert.Equal("check body", brain.Activity);   // Task 11: a forced contact; a dead one is looked at, then the job
        world.Scripts.Execute("ai2_attack walker nobody");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
    }

    [Fact]
    public void Two_ais_of_hostile_teams_fight_once_they_see_each_other()
    {
        // TCTF against Syndicate far from Konoko, both facing +X: the cop sees the thug 40 units ahead and attacks; the
        // thug, its back to the cop, fights back once hit (the training's demo fight).
        var cop = SpawnTests.Placement(2, "cop", x: 1000, team: CharacterTeam.TCTF);
        var thug = SpawnTests.Placement(3, "thug", x: 1040, team: CharacterTeam.Syndicate);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn cop\nai2_spawn thug\n}" },
            placements: new[] { LevelWorlds.Player(), cop, thug }));
        world.Start();
        var copBrain = (ScriptedBrain)world.Characters.Find(BslValue.Of("cop"))!.Brain;
        var thugBrain = (ScriptedBrain)world.Characters.Find(BslValue.Of("thug"))!.Brain;
        RunUntil(world, () => copBrain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("fight thug", copBrain.Activity);
        Assert.False(thugBrain.Fighting);
        RunUntil(world, () => thugBrain.Fighting, 600);
        Assert.True(thugBrain.Ai.Knowledge.Find(world.Characters.Find(BslValue.Of("cop"))!.Fighter)!.HurtUs);
        int health = world.Characters.All.Where(c => c.Index > 0).Sum(c => c.Fighter.Health);
        Run(world, 900);
        Assert.True(world.Characters.All.Where(c => c.Index > 0).Sum(c => c.Fighter.Health) < health);   // more blows landed
    }

    [Fact]
    public void A_revived_character_starts_its_job_again()
    {
        var (world, walker, brain) = Patroller();
        world.Scripts.Execute("ai2_dopath walker errand");
        world.Scripts.Execute("chr_death_lock walker 1");
        world.Scripts.Execute("chr_set_health walker 0");
        Run(world, 10);
        Assert.Same(Errand, brain.Current!.Path);

        world.Scripts.Execute("chr_set_health walker 50");
        Assert.True(walker.Fighter.Alive);
        world.Step();
        Assert.Same(Job, brain.Current!.Path);
        Assert.True(brain.OnJob);
    }

    [Fact]
    public void Ai2_setmovementmode_sets_the_mode_and_an_unknown_mode_is_an_error()
    {
        var (world, _, brain) = Patroller();
        world.Scripts.Execute("ai2_setmovementmode walker creep");
        Assert.Equal(PathMovementMode.Creep, brain.Mode);
        Assert.Equal(PathMovementMode.Creep, brain.Current!.Mode);
        world.Scripts.Execute("ai2_dopath walker errand");
        Assert.Equal(PathMovementMode.Creep, brain.Current!.Mode);   // a new path starts in the character's mode
        world.Step();
        Assert.Equal(PathMovementMode.Run, brain.Mode);   // until a mode point changes it

        world.Scripts.Execute("ai2_setmovementmode walker sideways");
        Assert.Equal(1, world.Log.Errors);
        world.Scripts.Execute("ai2_setmovementmode 0 run");   // the player has no scripted brain: nothing happens
        Assert.Equal(1, world.Log.Errors);
    }

    [Fact]
    public void A_missing_path_is_a_missing_object_and_a_blocked_leg_is_logged_as_unstick()
    {
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 80), new Vector3(200, 40, 85));
        var (world, _, brain) = Patroller(collision: wall);
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        world.Scripts.Execute("ai2_dopath walker nowhere");
        Assert.Equal(1, world.Log.MissingObjects["path nowhere"]);

        world.Scripts.Execute("ai2_dopath walker errand");
        RunUntil(world, () => brain.OnJob);
        Assert.Equal(new[] { "unstick walker errand #1" }, world.Brains.Unsticks);
        Assert.Contains("unstick walker errand #1", lines);
    }
}
