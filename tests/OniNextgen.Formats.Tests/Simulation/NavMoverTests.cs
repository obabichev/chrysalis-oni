using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav's route following (rulings "Following", "Path errors", "Wall runs"): <see cref="NavMover"/> under <see cref="PathFollower"/>.</summary>
public class NavMoverTests
{
    /// <summary>Where the player waits: outside every room, far from everything.</summary>
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>
    /// One room, 4-unit cells, x 0..76, z 0..24, with a 3 × 3-cell crate (x 30..42, z 6..18, a wall box) ringed by near-wall
    /// cells in its middle: the straight line from (8, 12) to (68, 12) runs into it.
    /// </summary>
    private static LevelNavigation Crate() => NavWorlds.FromMap(4,
        "....................",
        ".......,,,,,........",
        ".......,###,........",
        ".......,###,........",
        ".......,###,........",
        ".......,,,,,........",
        "....................");

    /// <summary>
    /// Three rooms in a row, 4-unit cells: room 0 (x 0..28), a ghost doorway at x 32 (z −2..6), room 1 (x 36..64), an open
    /// door frame at x 68 (z −2..10), room 2 (x 72..100); the seams' other cells are walls.
    /// </summary>
    private static LevelNavigation Row() => NavWorlds.FromMap(4,
        "........|........D........",
        "........|........D........",
        "........=........D........",
        "........=........=........");

    /// <summary>A long open room: x 0..116, z 0..44.</summary>
    private static LevelNavigation Hall() => NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 30), 12).ToArray());

    private static CharacterPlacement Walker(Vector3 at, CharacterTeam team = CharacterTeam.TCTF) =>
        SpawnTests.Placement(2, "walker", team: team) with { Position = at, Scripts = CharacterScripts.None };

    private static PathPoint To(Vector3 point) => new(P.MoveToPoint, Point: point);

    /// <summary>A started world over <paramref name="nav"/> with the walker at <paramref name="at"/>, following <paramref name="path"/> alone (no AI).</summary>
    private static (LevelWorld World, Fighter Walker, PathFollower Follower) Follow(LevelNavigation nav, Vector3 at, PatrolPath path,
        IReadOnlyList<Box>? boxes = null)
    {
        var world = NavWorlds.World(nav, Away, new[] { Walker(at) }, boxes: boxes);
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var follower = new PathFollower(path, world.Data.Objects.Flags);
        walker.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        return (world, walker.Fighter, follower);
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

    private static float Flat(Fighter f, Vector3 point) => Vector2.Distance(f.Ground, new Vector2(point.X, point.Z));

    [Fact]
    public void A_patrol_walks_around_a_crate_to_its_point_without_unstick()
    {
        var goal = new Vector3(68, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(8, 0, 12), Path("p", 1, To(goal)));
        int unsticks = 0, plans = 0, waypoints = 0;
        follower.Unstuck += (_, _) => unsticks++;
        var states = new HashSet<NavMoveState>();
        RunUntil(world, () =>
        {
            if (follower.Nav is { } nav && !follower.Finished)
            {
                states.Add(nav.State);
                plans = Math.Max(plans, nav.Plans);
                waypoints = Math.Max(waypoints, nav.Waypoints.Count);
                Assert.Equal(0, nav.PathErrors);
            }
            return follower.Finished;
        }, 600);
        Assert.Equal(0, unsticks);
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(1, plans);
        Assert.True(waypoints >= 2, $"{waypoints} waypoints: not round the crate");
        Assert.Equal(new[] { NavMoveState.Walking }, states);
    }

    [Fact]
    public void A_route_through_two_doorways_is_walked_in_order()
    {
        var goal = new Vector3(96, 0, 4);
        var (world, walker, follower) = Follow(Row(), new Vector3(4, 0, 4), Path("p", 1, To(goal)));
        var rooms = new List<int>();
        var legs = new List<int>();
        NavRoute? route = null;
        RunUntil(world, () =>
        {
            int room = world.Nav.RoomOf(walker);
            if (rooms.Count == 0 || rooms[^1] != room) rooms.Add(room);
            if (follower.Nav is { Route: { } r } nav && (legs.Count == 0 || legs[^1] != nav.Leg))
            {
                legs.Add(nav.Leg);
                route = r;
            }
            return follower.Finished;
        }, 900);
        Assert.Equal(new[] { 0, 1, 2 }, rooms);
        Assert.Equal(new[] { 0, 1, 2 }, legs);
        Assert.Equal(new[] { 0, 1, 2 }, route!.Legs.Select(l => l.Room));
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
    }

    [Fact]
    public void Waypoints_are_passed_within_2_units_and_the_goal_within_the_points_distance()
    {
        var goal = new Vector3(68, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(8, 0, 12), Path("p", 1, PathFollowerTests.Mode(PathMovementMode.Walk), To(goal)));
        world.Step();
        var nav = follower.Nav!;
        var passed = new List<float>();
        float closest = float.PositiveInfinity, stride = 0;
        int waypoint = nav.Waypoint;
        var last = walker.Ground;
        RunUntil(world, () =>
        {
            stride = MathF.Max(stride, Vector2.Distance(last, walker.Ground));
            last = walker.Ground;
            if (nav.Waypoint != waypoint)
            {
                if (nav.Waypoint > waypoint) passed.Add(closest);   // not the goal: the point's distance ends the leg there
                waypoint = nav.Waypoint;
                closest = float.PositiveInfinity;
            }
            if (waypoint < nav.Waypoints.Count) closest = MathF.Min(closest, Vector2.Distance(walker.Ground, nav.Waypoints[waypoint]));
            return follower.Finished;
        }, 1200);
        Assert.True(passed.Count >= 2, $"{passed.Count} waypoints");
        // Seen once per tick: each was reached within 2 units (the walker moves at most one stride past the check).
        Assert.All(passed, d => Assert.InRange(d, 0, NavMover.WaypointReach + stride));
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance);
    }

    /// <summary>
    /// Room 0 (x 0..40) on the floor, stair room 1 (x 40..84: ten steps of 2 up to y 20 at x 76), room 2 (x 84..126) on
    /// the landing at y 20; the boxes are the steps.
    /// </summary>
    private static (LevelNavigation Nav, Box[] Steps) Stairs()
    {
        var flat = NavWorlds.FromMap(4,
            "..........|..........|..........",
            "..........|..........|..........",
            "..........|..........|..........",
            "..........|..........|..........");
        var rooms = flat.Rooms.ToArray();
        rooms[1] = rooms[1] with
        {
            Flags = BnvFlags.Room | BnvFlags.Stairs, Max = rooms[1].Max with { Y = 50 },
            StairPlane = new Vector4(-0.5f, 1, 0, 20), StairHeight = 30,   // the floor y = (x − 40) / 2
        };
        rooms[2] = rooms[2] with { Min = rooms[2].Min with { Y = 20 }, Max = rooms[2].Max with { Y = 50 } };
        var steps = Enumerable.Range(0, 10).Select(i => new Box(new Vector3(40 + 4 * i, 0, -10), new Vector3(140, 2 * (i + 1), 30))).ToArray();
        return (new LevelNavigation(rooms, flat.Connections), steps);
    }

    [Fact]
    public void A_stair_room_band_is_walked_up_and_down()
    {
        var (nav, steps) = Stairs();
        var up = new Vector3(110, 20, 6);
        var down = new Vector3(8, 0, 6);
        var (world, walker, follower) = Follow(nav, new Vector3(8, 0, 6), Path("p", 1, To(up), To(down)), steps);
        Assert.Equal(new[] { 0, 1, 2 }, world.Nav.Planner.Plan(down, up, walker).Route!.Legs.Select(l => l.Room));
        RunUntil(world, () => follower.Index == 1, 900);
        Assert.InRange(Flat(walker, up), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(20, walker.Position.Y, 1);
        RunUntil(world, () => follower.Finished, 900);
        Assert.InRange(Flat(walker, down), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(0, walker.Position.Y, 1);
        Assert.Equal(0, follower.Nav!.PathErrors);
    }

    [Fact]
    public void Pushed_off_the_route_by_more_than_12_units_replans_from_where_it_stands()
    {
        var goal = new Vector3(110, 0, 8);
        var (world, walker, follower) = Follow(Hall(), new Vector3(4, 0, 8), Path("p", 1, To(goal)));
        Run(world, 30);
        var nav = follower.Nav!;
        Assert.Equal((1, NavMoveState.Walking), (nav.Plans, nav.State));
        walker.Controller.Push(new Vector2(0, 8), world.Combat.Level);   // 8: still on the route's segment within 12
        Run(world, 2);
        Assert.Equal(1, nav.Plans);
        walker.Controller.Push(new Vector2(0, 20), world.Combat.Level);
        Run(world, 2);
        Assert.Equal(2, nav.Plans);
        Assert.Equal(0, nav.PathErrors);
        RunUntil(world, () => follower.Finished, 900);
    }

    /// <summary>An ai2_dopath errand to (100, 0, 20) across <see cref="Hall"/>, and a wall the grid does not know at x 50..52.</summary>
    internal static (LevelWorld World, ScriptedBrain Brain, List<string> Lines) Blocked()
    {
        var errand = Path("errand", 6, PathFollowerTests.Mode(PathMovementMode.Run), To(new Vector3(100, 0, 20)));
        var world = NavWorlds.World(Hall(), Away, new[] { Walker(new Vector3(8, 0, 20)) }, characters: Paths(errand),
            boxes: new[] { new Box(new Vector3(50, 0, -20), new Vector3(52, 40, 60)) });
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        world.Scripts.Execute("ai2_dopath walker errand");
        return (world, AiWorlds.Brain(world, "walker"), lines);
    }

    [Fact]
    public void No_progress_for_60_ticks_replans_and_four_failures_skip_the_point_with_a_nopath_line()
    {
        var (world, brain, lines) = Blocked();
        world.Step();
        var nav = brain.Current!.Nav!;
        var errors = new List<(int Tick, NavFailure Failure)>();
        nav.PathError += f => errors.Add((world.Tick, f));
        RunUntil(world, () => brain.Current?.Path.Name != "errand", 900);
        Assert.Equal(Enumerable.Repeat(NavFailure.NoProgress, 4), errors.Select(e => e.Failure));
        // Each try walks into the wall again and stands there 60 ticks without progress.
        Assert.All(errors.Zip(errors.Skip(1)), p => Assert.InRange(p.Second.Tick - p.First.Tick, NavMover.ProgressTicks, NavMover.ProgressTicks + 30));
        Assert.Equal(new[] { "nopath walker errand #1" }, world.Brains.PathErrors);
        Assert.Contains("nopath walker errand #1", lines);
        Assert.Empty(world.Brains.Unsticks);
        Assert.Null(brain.Current);   // the errand ended; no job: idle
    }

    [Fact]
    public void A_goal_that_moves_a_little_keeps_the_route_and_a_big_move_replans_at_most_every_20_ticks()
    {
        var nav = NavWorlds.FromMap(4,
            "..............................|..........",
            "..............................|..........",
            "..............................|..........",
            "..............................|..........");
        var world = NavWorlds.World(nav, Away, new[] { Walker(new Vector3(4, 0, 6)) });
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var mover = new NavMover(world, walker.Fighter);
        var goal = new Vector3(100, 0, 6);
        walker.Brain = new DelegateBrain((_, _) => new CombatIntent(mover.Step(goal, 4, true, false)));
        Run(world, 5);
        Assert.Equal(1, mover.Plans);

        // A little (half a unit a tick, 15 in all): the route stays, its end follows.
        for (int i = 0; i < 30; i++)
        {
            goal.Z = 6 + (i % 2 == 0 ? 0.5f : 0);
            goal.X += 0.5f;
            world.Step();
        }
        Assert.Equal(1, mover.Plans);
        Assert.Equal(goal.X, mover.Route!.Goal.X, 3);

        // A lot (10 units back and forth every tick) in the same room: a re-plan at most every 20 ticks.
        int before = mover.Plans;
        for (int i = 0; i < 60; i++)
        {
            goal.X = i % 2 == 0 ? 90 : 100;
            world.Step();
        }
        Assert.Equal(before + 3, mover.Plans);

        // Into the next room: at once.
        before = mover.Plans;
        goal = new Vector3(140, 0, 6);
        world.Step();
        Assert.Equal(before + 1, mover.Plans);
        Assert.Equal(1, mover.Route!.Legs[^1].Room);
        Assert.Equal(0, mover.PathErrors);
    }

    [Fact]
    public void A_goal_on_a_near_wall_cell_moving_within_its_cell_does_not_re_plan()
    {
        // Final review, Minor (b): the last waypoint follows a small goal move over a near-wall cell (as smoothing allows
        // the path's own dearest cell) instead of re-running the room's grid search every tick.
        var rows = Enumerable.Repeat(new string('.', 30), 7).ToArray();
        rows[3] = new string('.', 25) + ',' + new string('.', 4);   // the cell at x 100, z 12 is near a wall
        var world = NavWorlds.World(NavWorlds.FromMap(4, rows), Away, new[] { Walker(new Vector3(4, 0, 12)) });
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var mover = new NavMover(world, walker.Fighter);
        var goal = new Vector3(100, 0, 12);
        walker.Brain = new DelegateBrain((_, _) => new CombatIntent(mover.Step(goal, 4, true, false)));
        Run(world, 5);
        Assert.Equal((1, NavMoveState.Walking), (mover.Plans, mover.State));
        Assert.Single(mover.Waypoints);

        var searched = new List<int>();
        for (int i = 0; i < 30; i++)
        {
            goal.X = 100 + (i % 2 == 0 ? 0.5f : -0.5f);
            goal.Z = 12 + (i % 3 == 0 ? 0.5f : 0);
            world.Step();
            if (world.Nav.BudgetLeft != NavSystem.ExpansionsPerTick) searched.Add(world.Tick);
        }
        Assert.Empty(searched);
        Assert.Equal(1, mover.Plans);
        Assert.Equal(new Vector2(goal.X, goal.Z), mover.Waypoints[^1]);
        Assert.Equal(NavMoveState.Walking, mover.State);
    }

    [Fact]
    public void A_pursuit_errand_with_no_route_ends_as_arrived_where_it_stands()
    {
        // Two rooms with door 1 between them; the guard in room 0 hears a gunshot of Konoko's in room 1 and pursues (a
        // route exists); then the door is locked before it moves (Task 7: with the door locked already, no route means
        // no pursuit at all, ruling "Pursuit distance by path").
        var two = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var guard = SpawnTests.Placement(2, "guard") with { Position = new Vector3(8, 0, 8), Scripts = CharacterScripts.None };
        var world = NavWorlds.World(two, new Vector3(88, 0, 8), new[] { guard },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 8), yaw: 90) });
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        var brain = AiWorlds.Brain(world, "guard");
        var at = brain.Character.Fighter.Position;
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Ai.Mode));
        world.Scripts.Execute("door_lock 1");
        RunUntil(world, () => world.Brains.PathErrors.Count > 0, 120);
        Assert.Equal(new[] { "nopath guard pursuit #1" }, world.Brains.PathErrors);
        Run(world, 30);
        Assert.Null(brain.Errand);
        Assert.Equal(AiState.Pursuit, brain.State);
        Assert.NotEqual(CharacterPursuit.GoTo, brain.Ai.Mode);   // arrived: it looks around where it stands
        Assert.InRange(Vector3.Distance(at, brain.Character.Fighter.Position), 0, 3);
        Assert.Single(world.Brains.PathErrors);
        Assert.Empty(world.Brains.Unsticks);
    }

    [Fact]
    public void A_door_jammed_during_a_chase_counts_again_once_unjammed()
    {
        // Final review, Important 1: the guard waits at door 1 during a pursuit, the door jams (a DoorShut path error that
        // gives the door up and ends the chase), then it is unjammed: the door counts again for that guard's routes and
        // its pursuit path distance (the chase target is forgotten too).
        var two = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var guard = SpawnTests.Placement(2, "guard") with { Position = new Vector3(8, 0, 8), Scripts = CharacterScripts.None };
        var world = NavWorlds.World(two, new Vector3(88, 0, 8), new[] { guard },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 8), yaw: 90) });
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        var brain = AiWorlds.Brain(world, "guard");
        var self = brain.Character.Fighter;
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Ai.Mode));
        RunUntil(world, () => brain.Errand?.Nav?.WaitingFor is not null && world.Tick % NavSystem.RefreshTicks != 0, 300);
        var failures = new List<NavFailure>();
        brain.Errand!.Nav!.PathError += failures.Add;
        world.Scripts.Execute("door_jam 1");
        RunUntil(world, () => world.Brains.PathErrors.Count > 0, 30);
        Assert.Equal(new[] { NavFailure.DoorShut }, failures);
        Assert.Equal(new[] { "nopath guard pursuit #1" }, world.Brains.PathErrors);
        Assert.Null(brain.Errand);
        world.Scripts.Execute("door_unjam 1");
        Run(world, NavSystem.RefreshTicks);
        Assert.NotNull(world.Nav.PathDistance(self.Position, world.Player!.Position, 400, self));
        Assert.All(world.Nav.Graph.ConnectionsOf(world.Doors.All[0]), c => Assert.True(world.Nav.MayCross(c, self)));
    }

    [Fact]
    public void Without_navigation_it_walks_straight_and_unsticks_as_in_5a()
    {
        var flag = Flag(1, 0, 150);
        var path = Path("p", 1, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 2));
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 80), new Vector3(200, 40, 85));
        var (world, walker, _) = PathFollowerTests.World(new[] { flag, Flag(2, -100, 0) }, new[] { path }, collision: wall);
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        var follower = new PathFollower(path, world.Data.Objects.Flags);
        walker.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        var skipped = new List<int>();
        follower.Unstuck += (_, i) => skipped.Add(i);
        RunUntil(world, () => follower.Index > 0, 600);
        Assert.Equal(new[] { 0 }, skipped);
        Assert.Null(follower.Nav);
        Assert.False(world.Nav.Available);
        Assert.Equal(new[] { "warning: the level has no navigation, characters walk straight (walker first)" }, lines);
    }

    [Fact]
    public void A_start_outside_every_room_walks_straight_to_rejoin_the_graph()
    {
        var goal = new Vector3(60, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(-40, 0, 26), Path("p", 1, To(goal)));
        world.Step();
        Assert.Equal((NavMoveState.Straight, NavFailure.StartOutside), (follower.Nav!.State, follower.Nav.LastFailure));
        Assert.True(walker.Intent.Move.Moving);
        RunUntil(world, () => follower.Nav.Route is not null, 300);
        Assert.Equal(0, world.Nav.RoomOf(walker));
        RunUntil(world, () => follower.Finished, 900);
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(0, follower.Nav.PathErrors);
    }

    [Fact]
    public void A_straight_walk_outside_every_room_stops_at_a_ledge()
    {
        // The fight sweep (levels 3, 8): off the grid the walk is straight, and it ran gunmen off balconies toward her.
        var goal = new Vector3(60, -60, 12);
        var boxes = new[] { new Box(new Vector3(-90, -10, 0), new Vector3(-20, 0, 60)), new Box(new Vector3(-90, -70, -100), new Vector3(200, -60, 200)) };
        var (world, walker, follower) = Follow(Crate(), new Vector3(-40, 0, 26), Path("p", 1, To(goal)), boxes);
        world.Step();
        Assert.Equal((NavMoveState.Straight, NavFailure.StartOutside), (follower.Nav!.State, follower.Nav.LastFailure));
        for (int i = 0; i < 240; i++) world.Step();
        Assert.True(walker.Position.Y > -1 && walker.Position.X > -36, $"at {walker.Position}");   // it went to the edge
    }

    [Fact]
    public void Sixty_ticks_of_moving_into_a_wall_log_one_wallrun()
    {
        var (world, brain, lines) = Blocked();
        RunUntil(world, () => world.Brains.WallRuns.Count > 0, 600);
        Assert.Equal(new[] { "wallrun walker path errand #1" }, world.Brains.WallRuns);
        Assert.Contains("wallrun walker path errand #1", lines);
        RunUntil(world, () => brain.Current is null, 900);   // re-plans and the skip do not log it again
        Assert.Single(world.Brains.WallRuns);
    }

    [Fact]
    public void Route_state_is_in_the_hash()
    {
        LevelWorld Make() => Blocked().World;
        var one = Make();
        var two = Make();
        for (int i = 0; i < 100; i++)
        {
            one.Step();
            two.Step();
            Assert.Equal(one.StateHash(), two.StateHash());
        }
        AiWorlds.Brain(one, "walker").Current!.Nav!.Reset();
        Assert.NotEqual(one.StateHash(), two.StateHash());
    }

    /// <summary>Takes the whole budget in the Timer phase of the next tick (it is added after the navigation system).</summary>
    private sealed class Hog(LevelWorld world) : ILevelSystem
    {
        public bool On { get; set; }

        public void Register(CommandRegistry commands)
        {
        }

        public void Step(LevelPhase phase)
        {
            if (phase != LevelPhase.Timer || !On) return;
            On = false;
            Assert.True(world.Nav.TryReserve(world.Player!, world.Tick));
            world.Nav.Release(world.Player!, NavSystem.ExpansionsPerTick);
        }

        public void Hash(StateHasher hasher)
        {
        }
    }

    [Fact]
    public void While_its_request_is_queued_it_stands()
    {
        var goal = new Vector3(68, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(8, 0, 12), Path("p", 1, To(goal)));
        var hog = new Hog(world) { On = true };
        world.Add(hog);
        var at = walker.Position;
        world.Step();
        Assert.Equal(NavMoveState.Planning, follower.Nav!.State);
        Assert.False(walker.Intent.Move.Moving);
        Assert.Equal(new[] { walker }, world.Nav.Queue);
        Assert.Equal(at, walker.Position);
        world.Step();
        Assert.Equal(NavMoveState.Walking, follower.Nav.State);
        Assert.True(walker.Intent.Move.Moving);
        Assert.Empty(world.Nav.Queue);
    }
}
