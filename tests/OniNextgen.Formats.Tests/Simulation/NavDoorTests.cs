using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav's doors on the move (rulings "Doors on the move", "Manual doors"): waits, openings, locks, give-ups.</summary>
public class NavDoorTests
{
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>Two rooms (x 0..44 and 52..96, z 0..16) and a door frame at x 48 (z −2..14, midpoint (48, 0, 6)).</summary>
    private static LevelNavigation TwoRooms() => NavWorlds.FromMap(4,
        "............D............",
        "............D............",
        "............D............",
        "............D............");

    /// <summary>
    /// <see cref="TwoRooms"/> 40 deep, with a wall (ringed by near-wall cells) below the door frame and a ghost doorway at
    /// z 30..42 (a way round).
    /// </summary>
    private static LevelNavigation WayRound() => NavWorlds.FromMap(4,
        "............D............",
        "............D............",
        "............D............",
        "............D............",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "............|............",
        "............|............",
        "............|............");

    private static readonly Vector3 DoorAt = new(48, 0, 6);
    private static readonly Vector3 West = new(8, 0, 6), East = new(88, 0, 6);

    /// <summary>Door 1 in the frame (16 wide, facing along x).</summary>
    private static LevelDoor Door(DoorFlags flags = 0, float radius = 30, bool animated = true) =>
        NavWorlds.Door(1, DoorAt, flags, yaw: 90, radius: radius, animated: animated);

    /// <summary>A started world with the walker at <paramref name="from"/> following a run to <paramref name="to"/> alone.</summary>
    private static (LevelWorld World, Fighter Walker, PathFollower Follower) Walk(LevelNavigation nav, LevelDoor door, Vector3 from, Vector3 to)
    {
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = from, Scripts = CharacterScripts.None };
        var world = NavWorlds.World(nav, Away, new[] { walker }, new[] { door }, doorHalfWidth: 8);
        var fighter = world.Characters.Find(BslValue.Of("walker"))!;
        var follower = new PathFollower(Path("p", 1, PathFollowerTests.Mode(PathMovementMode.Run), new PathPoint(P.MoveToPoint, Point: to)),
            world.Data.Objects.Flags);
        fighter.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        return (world, fighter.Fighter, follower);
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

    private static float Flat(Fighter f, Vector3 point) => Vector2.Distance(f.Ground, new Vector2(point.X, point.Z));

    [Fact]
    public void An_ai_walks_up_to_a_closed_door_waits_at_its_wait_point_and_goes_through_once_it_opens()
    {
        // An activation radius of 12: the door opens only once the walker is about at its wait point (7 from the door).
        var (world, walker, follower) = Walk(TwoRooms(), Door(radius: 12), West, East);
        var door = world.Doors.All[0];
        int waited = 0;
        Vector3? waitedAt = null;
        RunUntil(world, () =>
        {
            if (follower.Nav is { State: NavMoveState.WaitingForDoor } nav)
            {
                Assert.Same(door, nav.WaitingFor);
                if (!walker.Intent.Move.Moving)
                {
                    waited++;
                    waitedAt ??= walker.Position;
                }
            }
            return follower.Finished;
        }, 900);
        Assert.InRange(waited, 10, 60);   // the door's opening until its panels no longer fill the doorway
        var wait = NavMover.WaitPoint(door, world.Nav.Graph.Connections[world.Nav.Graph.ConnectionsOf(door)[0]], walker);
        Assert.InRange(Vector2.Distance(new Vector2(waitedAt!.Value.X, waitedAt.Value.Z), new Vector2(DoorAt.X - 7, DoorAt.Z)), 0,
            NavMover.WaypointReach + 0.5f);
        Assert.Equal(DoorAt.X + 7, wait.X, 3);   // seen from the far side now: the other side of the door
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(1, world.Nav.RoomOf(walker));
    }

    [Fact]
    public void It_never_pushes_against_a_closed_door()
    {
        var (world, walker, follower) = Walk(TwoRooms(), Door(radius: 12), West, East);
        var door = world.Doors.All[0];
        RunUntil(world, () =>
        {
            Assert.False(door.Closed && walker.Controller.LastMove.HitWall && Math.Abs(walker.Position.X - DoorAt.X) < 10,
                $"pushing the closed door at tick {world.Tick}");
            return follower.Finished;
        }, 900);
    }

    [Fact]
    public void The_door_stays_open_while_it_is_in_the_doorway()
    {
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = West, Scripts = CharacterScripts.None };
        var world = NavWorlds.World(TwoRooms(), Away, new[] { walker }, new[] { Door() }, doorHalfWidth: 8);
        var fighter = world.Characters.Find(BslValue.Of("walker"))!;
        var follower = new PathFollower(Path("p", 1, new PathPoint(P.MoveToPoint, Point: DoorAt), new PathPoint(P.Pause, Frames: 100000)),
            world.Data.Objects.Flags);
        fighter.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        var door = world.Doors.All[0];
        RunUntil(world, () => follower.Index == 1, 600);
        for (int i = 0; i < 600; i++)
        {
            world.Step();
            Assert.False(door.Closed, $"closed at tick {world.Tick}");
        }
    }

    [Fact]
    public void A_locked_door_is_routed_around_when_another_way_exists()
    {
        var (world, walker, follower) = Walk(WayRound(), Door(DoorFlags.InitialLocked), West, East);
        bool waited = false;
        RunUntil(world, () =>
        {
            waited |= follower.Nav?.WaitingFor is not null;
            return follower.Finished;
        }, 1200);
        Assert.False(waited);
        Assert.True(world.Doors.All[0].Closed);
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
    }

    [Fact]
    public void A_door_that_locks_while_an_ai_waits_at_it_sends_it_another_way_or_ends_the_leg_with_a_path_error()
    {
        // A door that never opens (its class has no animation): the walker waits at it; then the door is locked.
        foreach (bool wayRound in new[] { true, false })
        {
            var (world, walker, follower) = Walk(wayRound ? WayRound() : TwoRooms(), Door(animated: false), West, East);
            RunUntil(world, () => follower.Nav?.State == NavMoveState.WaitingForDoor && !walker.Intent.Move.Moving, 600);
            var errors = new List<NavFailure>();
            follower.Nav!.PathError += errors.Add;
            world.Scripts.Execute("door_lock 1");
            if (wayRound)
            {
                RunUntil(world, () => follower.Finished, 1200);   // re-planned within the tick: round by the ghost doorway
                Assert.Empty(errors);
                Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
            }
            else
            {
                world.Step();
                Assert.Equal(new[] { NavFailure.NoRoute }, errors);
                Assert.Equal(NavMoveState.Failed, follower.Nav.State);
                Assert.False(walker.Intent.Move.Moving);
            }
        }
    }

    [Fact]
    public void A_wait_longer_than_240_ticks_replans_without_that_door()
    {
        var (world, walker, follower) = Walk(WayRound(), Door(animated: false), West, East);
        RunUntil(world, () => follower.Nav?.State == NavMoveState.WaitingForDoor, 600);
        int from = world.Tick;
        var errors = new List<(int Tick, NavFailure Failure)>();
        follower.Nav!.PathError += f => errors.Add((world.Tick, f));
        RunUntil(world, () => follower.Finished, 1500);
        Assert.Equal(NavFailure.DoorShut, Assert.Single(errors).Failure);
        Assert.InRange(errors[0].Tick - from, NavMover.DoorWaitTicks - 1, NavMover.DoorWaitTicks + 1);
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
        Assert.True(world.Doors.All[0].Closed);
    }

    [Fact]
    public void A_manual_door_on_the_route_is_opened_when_the_ai_comes_within_its_radius()
    {
        var (world, walker, follower) = Walk(TwoRooms(), Door(DoorFlags.Manual), West, East);
        var door = world.Doors.All[0];
        float? openedAt = null;
        world.Doors.PhaseChanged += (_, phase) =>
        {
            if (phase == DoorPhase.Opening) openedAt ??= Vector3.Distance(walker.Position, DoorAt);
        };
        RunUntil(world, () => follower.Finished, 900);
        Assert.InRange(openedAt!.Value, 25, 30);   // as it came within the radius (30), a few units a tick
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
        Assert.True(door.Manual);
    }

    [Fact]
    public void A_oneway_locked_door_lets_it_through_from_its_open_side_only()
    {
        var opens = new List<bool>();
        foreach (var (from, to) in new[] { (West, East), (East, West) })
        {
            var (world, walker, follower) = Walk(TwoRooms(), Door(DoorFlags.InitialLocked | DoorFlags.OneWay), from, to);
            var door = world.Doors.All[0];
            bool open = door.CanOpen(walker);
            opens.Add(open);
            var errors = new List<NavFailure>();
            world.Step();
            follower.Nav!.PathError += errors.Add;
            if (open)
            {
                RunUntil(world, () => follower.Finished, 900);
                Assert.InRange(Flat(walker, to), 0, PathFollower.ArriveDistance + 2);
                Assert.Empty(errors);
            }
            else
            {
                Assert.Equal((NavMoveState.Failed, NavFailure.NoRoute), (follower.Nav.State, follower.Nav.LastFailure));
                RunUntil(world, () => follower.Finished, 600);   // four errors skip the point
                Assert.InRange(Flat(walker, from), 0, 1);
            }
        }
        Assert.Equal(1, opens.Count(o => o));   // one side is the open side
    }
}
