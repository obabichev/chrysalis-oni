using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Path, R-Move (the ruling "Routes"), R-Arrive, R-Guard (scripted-characters.md §4, §6, §16).</summary>
public class PathFollowerTests
{
    /// <summary>A flag on the floor at (x, 0, z) facing <paramref name="facing"/> degrees.</summary>
    internal static FlagObject Flag(int id, float x, float z, float facing = 0) =>
        new((uint)(9000 + id), new Vector3(x, 0, z), new Vector3(0, facing, 0), 0, id, "");

    internal static PatrolPath Path(string name, int patrolId, params PathPoint[] points) => Path(name, patrolId, false, points);

    internal static PatrolPath Path(string name, int patrolId, bool returnToNearest, params PathPoint[] points) =>
        new((uint)(7000 + patrolId), name, patrolId, returnToNearest, points);

    internal static LevelCharacterData Paths(params PatrolPath[] paths) => new()
    {
        PathsByName = paths.ToDictionary(p => p.Name),
        PathsById = paths.ToDictionary(p => p.PatrolId),
        Neutrals = new Dictionary<int, NeutralBehavior>(),
        LegacySetups = new Dictionary<int, LegacySetup>(),
        Corpses = CorpseArray.Empty,
        Issues = Array.Empty<LoadIssue>(),
    };

    internal static PathPoint Mode(PathMovementMode mode) => new(P.MovementMode, Value: (int)mode);

    /// <summary>
    /// A started level: the player at the origin, <c>walker</c> (team TCTF, a friend of hers) at (0, 0, 50) facing +X,
    /// created by <c>main</c>, with the given flags, paths and extra script functions; <c>dprint</c> lines go to the log.
    /// </summary>
    internal static (LevelWorld World, ScriptCharacter Walker, List<string> Log) World(IReadOnlyList<FlagObject> flags,
        IReadOnlyList<PatrolPath> paths, string functions = "", BoxCollisionWorld? collision = null,
        CharacterJob job = CharacterJob.None, int patrolId = 0, CharacterTeam team = CharacterTeam.TCTF)
    {
        var walker = SpawnTests.Placement(2, "walker", team: team) with { Job = job, PatrolId = patrolId };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn walker\n}\n" + functions },
            placements: new[] { LevelWorlds.Player(), walker }, objects: LevelWorlds.Objects(flags: flags),
            characters: Paths(paths.ToArray())), collision: collision);
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        return (world, world.Characters.Find(BslValue.Of("walker"))!, log);
    }

    /// <summary><paramref name="walker"/> follows <paramref name="path"/> alone (no fights): its brain is the follower.</summary>
    private static PathFollower Follow(LevelWorld world, ScriptCharacter walker, PatrolPath path)
    {
        var follower = new PathFollower(path, world.Data.Objects.Flags);
        walker.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        return follower;
    }

    private static int RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return i;
            world.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static float Distance(Fighter f, FlagObject flag) => Vector2.Distance(f.Ground, new Vector2(flag.Position.X, flag.Position.Z));

    /// <summary>Found by the real-level saves test: level 6's patrol script ends the path it was started from, and the brain went on asking the path it had just lost.</summary>
    [Fact]
    public void A_script_that_ends_the_path_it_was_started_from_leaves_the_walker_idle()
    {
        var path = Path("p", 1, new PathPoint(P.WaitScript, Value: 7), new PathPoint(P.Pause, Frames: 100));
        var (world, walker, _) = World(new[] { Flag(1, 0, 150) }, new[] { path }, "func void patrolscript0007(string who)\n{\nplayback_block walker nofilm interp 30\n}\n");
        Assert.True(world.Scripts.Execute("ai2_dopath walker p").Ok);
        var brain = (ScriptedBrain)walker.Brain;
        Assert.NotNull(brain.Current);
        world.Step();   // the wait point runs its script from inside the brain's step of the path
        Assert.Null(brain.Current);
        Assert.Equal("idle", brain.Activity);
        world.Step();
    }

    [Fact]
    public void Instant_points_fall_through_in_the_same_tick()
    {
        var path = Path("p", 1, Mode(PathMovementMode.Run), new PathPoint(P.IgnorePlayer, Value: 1), new PathPoint(P.StartScript, Value: 7),
            new PathPoint(P.LookAtFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 1));
        var (world, walker, log) = World(new[] { Flag(1, 0, 150) }, new[] { path },
            "func void patrolscript0007(string who)\n{\ndprint(who)\nsleep 100\ndprint(\"late\")\n}\n");
        var follower = new PathFollower(path, world.Data.Objects.Flags);

        var move = follower.Step(world, walker.Fighter);

        Assert.Equal((4, true, PathMovementMode.Run, false), (follower.Index, follower.LockedIn, follower.Mode, follower.Finished));
        Assert.Equal(new[] { "walker" }, log);   // the script started with the character's name and the path moved on
        Assert.Equal(new Vector2(0, 1), move.Direction);
        Assert.False(move.Walk || move.Crouch);
        Assert.Equal("path p #4", follower.Activity);
    }

    [Theory]
    [InlineData(PathMovementMode.ByAlertLevel, true, false)]
    [InlineData(PathMovementMode.Walk, true, false)]
    [InlineData(PathMovementMode.WalkNoAim, true, false)]
    [InlineData(PathMovementMode.Run, false, false)]
    [InlineData(PathMovementMode.RunNoAim, false, false)]
    [InlineData(PathMovementMode.Creep, true, true)]
    [InlineData(PathMovementMode.Crouch, false, true)]
    public void Movement_modes_pick_walk_run_and_crouch(PathMovementMode mode, bool walk, bool crouch)
    {
        var path = Path("p", 1, Mode(mode), new PathPoint(P.MoveToFlag, Flag: 1));
        var (world, walker, _) = World(new[] { Flag(1, 0, 150) }, new[] { path });
        Follow(world, walker, path);
        world.Step();
        Assert.Equal(!crouch, walker.Fighter.Intent.Move.Moving);   // crouched modes crouch down first (moving, it would roll)
        Run(world, 30);
        var move = walker.Fighter.Intent.Move;
        Assert.True(move.Moving);
        Assert.Equal((walk, crouch), (move.Walk, move.Crouch));
    }

    [Fact]
    public void Stop_mode_stands_still_and_a_stop_point_ends_the_path()
    {
        var (world, walker, _) = World(new[] { Flag(1, 0, 150) }, Array.Empty<PatrolPath>());
        var still = new PathFollower(Path("p", 1, Mode(PathMovementMode.Stop), new PathPoint(P.MoveToFlag, Flag: 1)), world.Data.Objects.Flags);
        Assert.False(still.Step(world, walker.Fighter).Moving);
        Assert.Equal((1, false), (still.Index, still.Finished));

        var stop = new PathFollower(Path("q", 2, new PathPoint(P.Stop), new PathPoint(P.MoveToFlag, Flag: 1)), world.Data.Objects.Flags);
        Assert.False(stop.Step(world, walker.Fighter).Moving);
        Assert.True(stop.Finished);
        Assert.Equal("path q done", stop.Activity);
    }

    [Fact]
    public void Move_points_arrive_within_their_distance_and_a_pause_waits_its_frames()
    {
        var flags = new[] { Flag(1, 0, 100), Flag(2, 0, 200), Flag(3, 60, 200) };
        var path = Path("p", 1, Mode(PathMovementMode.Run), new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.Pause, Frames: 30),
            new PathPoint(P.MoveNearFlag, Flag: 2, Distance: 20), new PathPoint(P.MoveThroughFlag, Flag: 3), new PathPoint(P.Stop));
        var (world, walker, _) = World(flags, new[] { path });
        var follower = Follow(world, walker, path);

        RunUntil(world, () => follower.Index == 2);
        Assert.InRange(Distance(walker.Fighter, flags[0]), 0, PathFollower.ArriveDistance + 2);   // stopped near it (the run stop slides on)
        // The arrival tick starts the pause: it and 29 more stand, the 31st think moves on.
        Assert.Equal(30, RunUntil(world, () => follower.Index != 2));
        RunUntil(world, () => follower.Index == 4);
        Assert.InRange(Distance(walker.Fighter, flags[1]), PathFollower.ArriveDistance, 20 + 1);   // MoveNear: within 20, not at the flag
        RunUntil(world, () => follower.Finished);
        Assert.InRange(Distance(walker.Fighter, flags[2]), 0, PathFollower.ArriveDistance + 1);   // MoveThrough with 0: arrival
    }

    [Fact]
    public void Move_and_face_turns_to_the_flags_facing()
    {
        var flags = new[] { Flag(1, 0, 100, facing: 180) };
        var path = Path("p", 1, Mode(PathMovementMode.Run), new PathPoint(P.MoveAndFaceFlag, Flag: 1));
        var (world, walker, _) = World(flags, new[] { path });
        var follower = Follow(world, walker, path);

        RunUntil(world, () => follower.Finished);
        Assert.Equal(MathF.PI, MathF.Abs(walker.Fighter.Facing), 2);
    }

    [Fact]
    public void A_guard_turns_and_waits_its_frames_and_0_frames_guards_for_ever()
    {
        var flags = new[] { Flag(1, 0, 60, facing: 270) };
        var timed = Path("timed", 1, new PathPoint(P.Guard, Flag: 1, Frames: 120, Angle: 60), new PathPoint(P.Stop));
        var (world, walker, _) = World(flags, new[] { timed });
        var follower = Follow(world, walker, timed);
        RunUntil(world, () => follower.WaitLeft >= 0);
        Assert.Equal(-MathF.PI / 2, walker.Fighter.Facing, 2);   // 270° = −90°: facing −X
        Assert.Equal(119, follower.WaitLeft);
        Assert.Equal(120, RunUntil(world, () => follower.Finished));   // 119 more standing ticks, then the guard ends

        var forever = Path("forever", 2, new PathPoint(P.Guard, Flag: 1, Frames: 0, Angle: 60), new PathPoint(P.Stop));
        var guard = Follow(world, walker, forever);
        for (int i = 0; i < 1200; i++) world.Step();
        Assert.Equal((0, false, -1), (guard.Index, guard.Finished, guard.WaitLeft));
    }

    [Fact]
    public void Loop_jumps_to_the_first_point_and_loop_from_to_its_index()
    {
        var (world, walker, _) = World(Array.Empty<FlagObject>(), Array.Empty<PatrolPath>());
        var loop = Follow(world, walker, Path("loop", 1, new PathPoint(P.Pause, Frames: 5), Mode(PathMovementMode.Walk),
            new PathPoint(P.Pause, Frames: 5), new PathPoint(P.Loop)));
        var seen = new List<int>();
        for (int i = 0; i < 30; i++)
        {
            world.Step();
            if (seen.Count == 0 || seen[^1] != loop.Index) seen.Add(loop.Index);
        }
        Assert.Equal(new[] { 0, 2, 0, 2, 0, 2 }, seen);

        // LoopFrom 1 goes back to point 1; a LoopFrom pointing at itself goes on to the next point.
        var from = Follow(world, walker, Path("from", 2, new PathPoint(P.Pause, Frames: 5), new PathPoint(P.Pause, Frames: 5),
            new PathPoint(P.LoopFrom, Value: 3), new PathPoint(P.Pause, Frames: 5), new PathPoint(P.LoopFrom, Value: 1)));
        seen.Clear();
        for (int i = 0; i < 30; i++)
        {
            world.Step();
            if (seen.Count == 0 || seen[^1] != from.Index) seen.Add(from.Index);
        }
        Assert.Equal(new[] { 0, 1, 3, 1, 3, 1 }, seen);
    }

    [Fact]
    public void A_path_of_instant_points_only_ends_with_a_warning()
    {
        var (world, walker, _) = World(Array.Empty<FlagObject>(), Array.Empty<PatrolPath>());
        var follower = new PathFollower(Path("spin", 1, Mode(PathMovementMode.Run), new PathPoint(P.Loop)), world.Data.Objects.Flags);
        Assert.False(follower.Step(world, walker.Fighter).Moving);
        Assert.True(follower.Finished);
        Assert.Contains(world.Log.Diagnostics, d => d.Severity == BslSeverity.Warning && d.Message == "path spin loops without moving");
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void A_wait_script_point_waits_for_its_function_and_a_missing_one_counts_as_finished()
    {
        var path = Path("p", 1, new PathPoint(P.WaitScript, Value: 1), new PathPoint(P.WaitScript, Value: 7000), new PathPoint(P.Pause, Frames: 600));
        var (world, walker, log) = World(Array.Empty<FlagObject>(), new[] { path },
            "func void patrolscript0001(string who)\n{\ndprint(who)\nsleep 40\ndprint(\"done\")\n}\n");
        var follower = Follow(world, walker, path);

        int waited = RunUntil(world, () => follower.Index != 0);
        Assert.Equal(new[] { "walker", "done" }, log);
        Assert.InRange(waited, 40, 42);
        Assert.Equal(2, follower.Index);   // patrolscript7000 does not exist: finished at once
        Assert.Equal(1, world.Log.MissingObjects["function patrolscript7000"]);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void A_point_whose_flag_is_missing_is_skipped_with_a_warning()
    {
        var path = Path("p", 1, new PathPoint(P.MoveToFlag, Flag: 19), new PathPoint(P.Guard, Flag: 1, Frames: 0));
        var (world, walker, _) = World(new[] { Flag(1, 0, 150) }, new[] { path });
        var follower = new PathFollower(path, world.Data.Objects.Flags);

        Assert.True(follower.Step(world, walker.Fighter).Moving);
        Assert.Equal(1, follower.Index);
        Assert.Equal(1, world.Log.MissingObjects["flag 19"]);
    }

    [Fact]
    public void A_wall_across_a_leg_skips_the_point_after_120_ticks_without_2_units_of_progress()
    {
        // A wall square across the walker's way from z 50 to the flag at z 150; the flag behind it.
        var collision = BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 80), new Vector3(200, 40, 85));
        var flags = new[] { Flag(1, 0, 150), Flag(2, 0, 20) };
        var path = Path("p", 1, Mode(PathMovementMode.Run), new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 2),
            new PathPoint(P.Guard, Flag: 2, Frames: 0));
        var (world, walker, _) = World(flags, new[] { path }, collision: collision);
        var follower = new PathFollower(path, world.Data.Objects.Flags);
        var unstuck = new List<(string Path, int Point)>();
        follower.Unstuck += (p, index) => unstuck.Add((p.Name, index));
        // The brain notes the last think in which the walker had come 2 units closer to flag 1, and the think that skipped it.
        float best = float.MaxValue;
        int lastProgress = -1, skipped = -1;
        walker.Brain = new DelegateBrain((w, self) =>
        {
            if (follower.Index == 1 && Distance(self, flags[0]) is var d && d < best - PathFollower.StuckProgress)
                (best, lastProgress) = (d, w.Tick);
            var move = follower.Step(world, self);
            if (skipped < 0 && follower.Index == 2) skipped = w.Tick;
            return new CombatIntent(move);
        });

        RunUntil(world, () => follower.Index > 1);
        Assert.Equal(new[] { ("p", 1) }, unstuck);
        Assert.Equal(2, follower.Index);
        Assert.True(walker.Fighter.Position.Z < 80);   // it never got through
        Assert.Equal(PathFollower.StuckTicks, skipped - lastProgress);
        RunUntil(world, () => follower.Index == 3);   // the next leg (away from the wall) is walked normally
        Assert.Single(unstuck);
    }

    [Fact]
    public void A_fire_point_stands_faces_the_flag_for_its_frames_and_goes_on()
    {
        var path = Path("p", 1, new PathPoint(P.FaceToFlagAndFire, Flag: 1, Frames: 60, Angle: 10), new PathPoint(P.Pause, Frames: 100000));
        var (world, walker, _) = World(new[] { Flag(1, 200, 50, facing: 90) }, new[] { path });
        var follower = Follow(world, walker, path);
        var start = walker.Fighter.Position;
        Run(world, 40);
        Assert.Equal(0, follower.Index);
        Assert.NotNull(follower.Firing);
        Assert.Equal(10, follower.Firing!.Value.Spread);
        Assert.True(Vector3.Distance(start, walker.Fighter.Position) < 2, "it does not walk to the flag");
        Assert.True(walker.Fighter.Forward.X > 0.99f, "it faces the flag's place");
        Run(world, 30);
        Assert.Equal(1, follower.Index);
        Assert.Null(follower.Firing);
    }

    [Theory]
    [InlineData(P.Guard, P.MoveToFlag)]
    [InlineData(P.MoveAndFaceFlag, P.Guard)]
    public void A_skipped_face_or_guard_point_does_not_count_the_next_point_as_arrived(P stuck, P next)
    {
        // Flag 1 behind a wall; flag 2 at (60, 20), away from it: after the skip the walker must walk to flag 2.
        var collision = BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 80), new Vector3(200, 40, 85));
        var flags = new[] { Flag(1, 0, 150), Flag(2, 60, 20, facing: 90) };
        var path = Path("p", 1, Mode(PathMovementMode.Run), new PathPoint(stuck, Flag: 1, Frames: 30),
            new PathPoint(next, Flag: 2, Frames: 0), new PathPoint(P.Pause, Frames: 100000));
        var (world, walker, _) = World(flags, new[] { path }, collision: collision);
        var follower = Follow(world, walker, path);
        var unstuck = new List<int>();
        follower.Unstuck += (_, index) => unstuck.Add(index);

        RunUntil(world, () => follower.Index > 1);
        Assert.Equal(new[] { 1 }, unstuck);
        Run(world, 600);
        // Arrived (a run's stop slides a few units past); unfixed, it stayed where the skip left it, 80 units away.
        Assert.True(Distance(walker.Fighter, flags[1]) < 15,
            $"{Distance(walker.Fighter, flags[1])} units from flag 2");
    }

    [Fact]
    public void Resume_with_return_to_nearest_picks_the_nearest_movement_point()
    {
        var flags = new[] { Flag(1, 0, 100), Flag(2, 300, 50), Flag(3, -300, 50) };
        var nearest = Path("n", 1, true, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.Pause, Frames: 10),
            new PathPoint(P.MoveToFlag, Flag: 2), new PathPoint(P.MoveToFlag, Flag: 3));
        var (world, walker, _) = World(flags, new[] { nearest });
        var follower = new PathFollower(nearest, world.Data.Objects.Flags);
        follower.Resume(new Vector2(-250, 40));
        Assert.Equal(3, follower.Index);

        var keep = new PathFollower(nearest with { ReturnToNearest = false }, world.Data.Objects.Flags);
        keep.Resume(new Vector2(-250, 40));
        Assert.Equal(0, keep.Index);
    }

    [Fact]
    public void ReturnToNearest_and_movement_modes_keep_their_meaning_on_nav()
    {
        // A hall (x 0..116, z 0..44) with navigation: the walker routes, and modes and ReturnToNearest work as on 5a's straight lines.
        var nav = NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 30), 12).ToArray());
        var points = new[] { new Vector3(20, 0, 8), new Vector3(60, 0, 8), new Vector3(100, 0, 8) };
        foreach (var (mode, walk) in new[] { (PathMovementMode.Walk, true), (PathMovementMode.Run, false) })
        {
            var path = Path("n", 1, true, new[] { Mode(mode) }.Concat(points.Select(p => new PathPoint(P.MoveToPoint, Point: p))).ToArray());
            var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = new Vector3(4, 0, 30) };
            var world = NavWorlds.World(nav, new Vector3(-400, 0, -400), new[] { walker });
            var fighter = world.Characters.Find(BslValue.Of("walker"))!;
            var follower = Follow(world, fighter, path);
            Run(world, 10);
            Assert.Equal((NavMoveState.Walking, walk, false), (follower.Nav!.State, fighter.Fighter.Intent.Move.Walk, fighter.Fighter.Intent.Move.Crouch));
            Assert.True(fighter.Fighter.Intent.Move.Moving);

            follower.Resume(new Vector2(96, 30));
            Assert.Equal(3, follower.Index);   // the point nearest to (96, 30)
            Assert.Equal((NavMoveState.Idle, 0), (follower.Nav.State, follower.Nav.Plans));
            world.Step();
            Assert.Equal(1, follower.Nav.Plans);
            Assert.Equal(points[2], follower.Nav.Route!.Goal);
        }
    }
}
