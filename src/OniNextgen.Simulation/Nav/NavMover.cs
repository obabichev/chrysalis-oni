using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>What a character's route following is doing.</summary>
public enum NavMoveState
{
    Idle,

    /// <summary>Its grid search waits for the budget (it stands).</summary>
    Planning,

    Walking,
    WaitingForDoor,
    Yielding,

    /// <summary>The last waypoint of the goal's room is reached.</summary>
    Arrived,

    /// <summary>The last plan failed (a path error); it stands until the next try.</summary>
    Failed,

    /// <summary>No navigation, or it stands outside every room: it walks straight (5a, with the unstick rule).</summary>
    Straight,
}

/// <summary>
/// One character's route following (R-Nav; rulings "Following", "Path errors", "Wall runs"): a route over the room graph
/// (<see cref="NavPlanner.Plan"/>), each room refined into grid waypoints when the walker enters it
/// (<see cref="NavPlanner.Refine"/>, within the tick's budget: <see cref="NavSystem.TryReserve"/>), followed by steering
/// straight at the next waypoint; a waypoint counts as reached within <see cref="WaypointReach"/> units or once passed
/// (its segment's end projected behind the walker), the last one of a room is the crossing into the next. It re-plans
/// from where it stands when (a) the overlay changed a room of the rest of the route after it was planned
/// (<see cref="NavSystem.RoomVersion"/>), (b) it is more than <see cref="OffRouteDistance"/> units off its segment,
/// (c) the goal moved: less than <see cref="GoalMoveTolerance"/> within the goal's room keeps the route and only moves
/// its end (the last room's waypoints are searched again only when the walker is in it and the straight way to the new
/// goal is not clear); a bigger move re-plans at most every <see cref="GoalReplanTicks"/> ticks, at once when the goal
/// left the planned goal room; (d) it came less than <see cref="ProgressDistance"/> units closer to its waypoint in
/// <see cref="ProgressTicks"/> ticks of walking. A failed plan (goal outside every room, no route, no grid path even with
/// impassable cells) and a no-progress re-plan count one path error (<see cref="PathError"/>); after a failure it stands
/// and tries again after <see cref="ProgressTicks"/> ticks. A start outside every room (or a level without navigation)
/// walks straight at the goal, trying to plan again every <see cref="GoalReplanTicks"/> ticks. Moving into a wall
/// (<see cref="CharacterController.LastMove"/>) for <see cref="WallRunTicks"/> consecutive ticks with less than
/// <see cref="ProgressDistance"/> units of progress raises <see cref="WallRun"/> once until the next <see cref="Reset"/>
/// (once per path point).
/// <para>Doors (ruling "Doors on the move"; ai.md §5 "Manual doors and AIs") [L]: walking a room whose exit has a door
/// that is <see cref="DoorState.Closed"/>, once the door's <see cref="WaitPoint"/> is within <see cref="AvoidLookahead"/>
/// (or it is within the door's activation radius) it goes there, walking the last <see cref="DoorApproach"/> units,
/// faces the door and stands until the door is no longer closed (proximity opens it; a Manual door it opens itself with
/// <see cref="Doors.Open"/> once within the radius, no use key); a door it may not open (locked or jammed meanwhile)
/// or a wait longer than <see cref="DoorWaitTicks"/> counts one path error and re-plans without that door
/// (<see cref="NavSystem.Shun"/>, until the next <see cref="Reset"/>). Other characters (ruling "Avoidance") [L]: a
/// living, colliding character within <see cref="AvoidLookahead"/> units ahead on its segment whose cylinder (both radii
/// + 1) the segment crosses and that stands or comes the other way (never <see cref="Ignore"/>, its target) is passed
/// beside: it steers to the point beside the blocker on its right, else on its left, whose offset from its own line is at
/// most <see cref="SideStep"/> and whose cells are passable and free; with neither, the character with the higher
/// <see cref="Fighter.Id"/> (or anyone facing a standing blocker) yields: it backs away from a coming blocker (stands
/// before a standing one) for up to <see cref="YieldTicks"/> ticks, then re-plans with the blocker stamped
/// (<see cref="NavSystem.Stamp"/>); the lower id walks on.</para>
/// </summary>
public sealed partial class NavMover
{
    public const float WaypointReach = 2f, OffRouteDistance = 12f, GoalMoveTolerance = 8f, ProgressDistance = 2f;
    public const int ProgressTicks = 60, MaxPathErrors = 4, WallRunTicks = 60, GoalReplanTicks = 20;
    public const int DoorWaitTicks = 240, YieldTicks = 60;
    public const float AvoidLookahead = 20f, SideStep = 8f;

    /// <summary>The last stretch to a door's wait point is walked (Oni units).</summary>
    public const float DoorApproach = 10f;

    private readonly LevelWorld _world;
    private readonly Fighter _self;
    private readonly List<Vector2> _waypoints = new();
    private Vector2 _from;
    private Vector3 _goal;
    private int _goalRoom = -1;
    private bool _refined;
    private int _plannedAt = int.MinValue / 2;
    private int _retryAt;
    private float _best = float.PositiveInfinity;
    private int _stall;
    private int _wallTicks, _lastStep = int.MinValue / 2;
    private float _wallFrom;
    private bool _wallLogged, _moved, _replan;
    private int _waitFrom, _yieldFrom;
    private Fighter? _ignore;

    public NavMover(LevelWorld world, Fighter self)
    {
        _ground = new MeleeGround(world.Combat.Level, world.Nav);
        _world = world;
        _self = self;
    }

    private readonly MeleeGround _ground;

    /// <summary>
    /// A Manual door on the route opens for it once within the door's radius (ruling "Manual doors", AIs) [L]. Off for the
    /// level walk harness's player (<see cref="HarnessWalker"/>), who presses the use key as a player does.
    /// </summary>
    public bool OpensManualDoors { get; init; } = true;

    /// <summary>
    /// The walk harness's player only: a door linked to the exit's connection that lies more than <see cref="OtherFloor"/> units
    /// above or below her is not waited at. Doors are linked within half a connection's width in 3-D [L], so on a wide
    /// connection a door stacked on the floor above (level 8's doors 9 over 8) can be the one linked; AIs keep the rule.
    /// </summary>
    public bool IgnoresOtherFloorDoors { get; init; }

    /// <summary>How far above or below a linked door is on another floor (units).</summary>
    public const float OtherFloor = 30;

    public NavMoveState State { get; private set; }
    public NavRoute? Route { get; private set; }

    /// <summary>The route's room being walked (an index into <see cref="NavRoute.Legs"/>).</summary>
    public int Leg { get; private set; }

    /// <summary>The current room's grid waypoints (Oni x, z), ending at its crossing or the goal.</summary>
    public IReadOnlyList<Vector2> Waypoints => _waypoints;

    /// <summary>The waypoint walked to (an index into <see cref="Waypoints"/>).</summary>
    public int Waypoint { get; private set; }

    /// <summary>Path errors since the last <see cref="Reset"/> (the 4-error skip counts them per point).</summary>
    public int PathErrors { get; private set; }

    /// <summary>Plans made since the last <see cref="Reset"/>.</summary>
    public int Plans { get; private set; }

    public NavFailure LastFailure { get; private set; }

    /// <summary>The closed door it waits at (null: none).</summary>
    public DoorState? WaitingFor { get; private set; }

    /// <summary>The character it yields to (null: none).</summary>
    public Fighter? YieldingTo { get; private set; }

    /// <summary>The goal it last planned for (where a failed route was to end; for the debug views).</summary>
    public Vector3 Goal => _goal;

    /// <summary>The world tick of its last <see cref="Step"/> (a mover not stepped for a tick is not moving its character).</summary>
    public int SteppedAt => _lastStep;

    /// <summary>Its combat or pursuit target: never avoided (the fight closes in) nor stamped for its searches.</summary>
    public Fighter? Ignore
    {
        get => _ignore;
        set
        {
            _ignore = value;
            _world.Nav.SetTarget(_self, value);
        }
    }

    public event Action<NavFailure>? PathError;
    public event Action? WallRun;

    /// <summary>
    /// One tick towards <paramref name="goal"/>: the intent to the next waypoint (walking, crouched as asked), or none
    /// while it plans, has failed, or has arrived (<see cref="State"/> tells). <paramref name="arrive"/> is the leg's
    /// arrival distance (the caller checks the goal itself).
    /// </summary>
    public MovementIntent Step(Vector3 goal, float arrive, bool walk, bool crouch)
    {
        int tick = _world.Tick;
        TrackWall(tick);
        var nav = _world.Nav;
        if (!nav.Available)
        {
            nav.WarnUnavailable(_world.NameOf(_self));
            State = NavMoveState.Straight;
            return Straight(goal, walk, crouch);
        }
        if (State == NavMoveState.Failed && tick < _retryAt) return Stand();
        if (State == NavMoveState.Straight && tick - _plannedAt < GoalReplanTicks) return Straight(goal, walk, crouch);
        if (Route is null || State is NavMoveState.Failed or NavMoveState.Straight || MustReplan(goal, tick))
        {
            if (!Plan(goal, tick)) return State == NavMoveState.Straight ? Straight(goal, walk, crouch) : Stand();
        }
        if (!_refined && !Refine(tick)) return Stand();

        var ground = _self.Ground;
        while (true)
        {
            while (Waypoint < _waypoints.Count && Reached(ground, _waypoints[Waypoint]))
            {
                _from = _waypoints[Waypoint++];
                ResetProgress();
            }
            if (Waypoint < _waypoints.Count) break;
            if (Leg + 1 >= Route!.Legs.Count)
            {
                State = NavMoveState.Arrived;
                return Stand();
            }
            Leg++;
            _refined = false;
            if (!Refine(tick)) return Stand();
        }

        var target = _waypoints[Waypoint];
        if (AtDoor(tick, ground, walk, crouch) is { } door) return door;
        if (Around(tick, ground, target, walk, crouch) is { } around) return around;
        float distance = Vector2.Distance(ground, target);
        if (distance < _best - ProgressDistance || float.IsPositiveInfinity(_best))
        {
            _best = distance;
            _stall = 0;
        }
        else if (++_stall >= ProgressTicks)
        {
            Fail(NavFailure.NoProgress, tick);   // re-plans on the next tick
            return Stand();
        }
        State = NavMoveState.Walking;
        return Go(target - ground, walk, crouch);
    }

    /// <summary>Forgets the route and the path errors (a new point, a new path).</summary>
    public void Reset()
    {
        Route = null;
        _waypoints.Clear();
        Leg = Waypoint = 0;
        State = NavMoveState.Idle;
        PathErrors = Plans = 0;
        LastFailure = NavFailure.None;
        WaitingFor = null;
        YieldingTo = null;
        _replan = false;
        _world.Nav.Unshun(_self);
        _refined = false;
        _goalRoom = -1;
        _plannedAt = int.MinValue / 2;
        _retryAt = 0;
        ResetProgress();
        _wallTicks = 0;
        _wallLogged = false;
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((int)State);
        hasher.Add(Leg);
        hasher.Add(Waypoint);
        hasher.Add(PathErrors);
        hasher.Add(Plans);
        hasher.Add(Route?.Version ?? -1);
        hasher.Add(Route?.Legs.Count ?? -1);
        hasher.Add(_waypoints.Count);
        hasher.Add(_goal);
        hasher.Add(_stall);
        hasher.Add(_wallTicks);
        hasher.Add(WaitingFor?.Id ?? -1);
        hasher.Add(YieldingTo?.Id ?? -1);
        hasher.Add(_waitFrom);
        hasher.Add(_yieldFrom);
    }

    /// <summary>
    /// Where to wait for <paramref name="door"/> on <paramref name="connection"/> (ruling "Doors on the move"): on the
    /// character's side of the door plane, in line with the connection's midpoint, as far from the plane as half the
    /// thickness of the door's quads + its radius + 1 (<see cref="DoorState.InDoorway"/>'s margin) + 2, inside the
    /// door's activation radius; at the character's height.
    /// </summary>
    public static Vector3 WaitPoint(DoorState door, NavConnection connection, Fighter self)
    {
        var normal = Vector3.Normalize(door.Normal with { Y = 0 });
        var at = door.Door.Object.Position;
        float half = 0;
        if (door.BoundsMin is { } min && door.BoundsMax is { } max)
        {
            var extent = (max - min) / 2;
            half = MathF.Abs(extent.X * normal.X) + MathF.Abs(extent.Z * normal.Z);
        }
        float distance = MathF.Min(half + self.Controller.Shape.Radius + 3, MathF.Sqrt(door.Door.Object.SquaredActivationRadius) - 1);
        float side = Vector3.Dot(normal, self.Position - at) < 0 ? -1 : 1;
        var mid = connection.Midpoint;
        float off = Vector3.Dot(normal, mid - at);   // the midpoint's own offset from the plane (0 for a door in its frame)
        var point = mid + normal * (side * distance - off);
        return point with { Y = self.Position.Y };
    }

    /// <summary>
    /// The door of the room's exit, while it is closed and near (its wait point within <see cref="AvoidLookahead"/>, or
    /// the walker within its activation radius): walk to the wait point (at a walk for the last
    /// <see cref="DoorApproach"/> units, so the stop does not slide into the door) until it is within
    /// <see cref="WaypointReach"/> of it or nearer the door plane than it, then stand facing the door; or give the door up.
    /// </summary>
    private MovementIntent? AtDoor(int tick, Vector2 ground, bool walk, bool crouch)
    {
        int exit = Route!.Legs[Leg].Exit;
        if (exit < 0 || _world.Nav.Graph.DoorOn(exit) is not { Closed: true } door
            || IgnoresOtherFloorDoors && MathF.Abs(door.Door.Object.Position.Y - _self.Position.Y) > OtherFloor)
        {
            WaitingFor = null;
            return null;
        }
        var wait = WaitPoint(door, _world.Nav.Graph.Connections[exit], _self);
        var to = new Vector2(wait.X, wait.Z) - ground;
        bool near = Vector3.DistanceSquared(_self.Position, door.Door.Object.Position) < door.Door.Object.SquaredActivationRadius;
        if (!near && to.Length() > AvoidLookahead)
        {
            WaitingFor = null;
            return null;
        }
        if (WaitingFor != door)
        {
            WaitingFor = door;
            _waitFrom = tick;
        }
        if (!door.CanOpen(_self) || tick - _waitFrom >= DoorWaitTicks)
        {
            Shun(door, tick);
            return Stand();
        }
        // Ruling "Manual doors": a Manual door on the route opens for an AI within its radius, no use key [L].
        if (OpensManualDoors && near && door.Manual && door.Phase == DoorPhase.Closed) _world.Doors.Open(door, _self);
        State = NavMoveState.WaitingForDoor;
        ResetProgress();
        // There: within reach of the wait point, or already nearer the door plane than it (a stop slides on).
        var normal = Vector2.Normalize(new Vector2(door.Normal.X, door.Normal.Z));
        var at = new Vector2(door.Door.Object.Position.X, door.Door.Object.Position.Z);
        bool there = to.Length() <= WaypointReach
                     || MathF.Abs(Vector2.Dot(ground - at, normal)) < MathF.Abs(Vector2.Dot(new Vector2(wait.X, wait.Z) - at, normal));
        if (!there) return Go(to, walk || to.Length() < DoorApproach, crouch);
        var face = new Vector2(door.Door.Object.Position.X, door.Door.Object.Position.Z) - ground;
        _moved = false;
        return new MovementIntent(Vector2.Zero, Crouch: crouch, Face: face.LengthSquared() > 1e-6f ? Vector2.Normalize(face) : null);
    }

    /// <summary>A door it may not open, or waited at too long: one path error, and a route without it.</summary>
    private void Shun(DoorState door, int tick)
    {
        _world.Nav.Shun(_self, door);
        WaitingFor = null;
        Fail(NavFailure.DoorShut, tick);
        _retryAt = tick + 1;
    }

    /// <summary>Another character in the way: step round it, yield, or walk on (ruling "Avoidance").</summary>
    private MovementIntent? Around(int tick, Vector2 ground, Vector2 target, bool walk, bool crouch)
    {
        var ahead = target - ground;
        float length = ahead.Length();
        Fighter? blocker = null;
        float nearest = float.PositiveInfinity, lateral = 0, clearance = 0;
        if (length > 1e-4f)
        {
            var dir = ahead / length;
            var right = new Vector2(dir.Y, -dir.X);
            float look = MathF.Min(AvoidLookahead, length + _self.Controller.Shape.Radius);
            foreach (var f in _world.Combat.Fighters)
            {
                if (f == _self || f == Ignore || !f.Collides) continue;
                var rel = f.Ground - ground;
                float along = Vector2.Dot(rel, dir), side = Vector2.Dot(rel, right);
                float clear = f.Controller.Shape.Radius + _self.Controller.Shape.Radius + 1;
                if (along <= 0 || along > look || MathF.Abs(side) >= clear) continue;
                var move = f.Intent.Move;
                if (move.Moving && Vector2.Dot(move.Direction, dir) >= 0) continue;   // going our way: followed, not avoided
                if (along >= nearest) continue;
                (blocker, nearest, lateral, clearance) = (f, along, side, clear);
            }
            if (blocker is not null)
            {
                foreach (float s in new[] { 1f, -1f })
                {
                    float offset = lateral + s * clearance;
                    if (MathF.Abs(offset) > SideStep + 1e-3f) continue;
                    var beside = ground + dir * nearest + right * offset;
                    if (!Free(beside, blocker, clearance) || !Free((ground + beside) / 2, blocker, clearance)) continue;
                    YieldingTo = null;
                    State = NavMoveState.Walking;
                    return Go(beside - ground, walk, crouch);
                }
                if (!blocker.Intent.Move.Moving || blocker.Id < _self.Id) return Yield(tick, ground, dir, blocker, crouch);
            }
        }
        YieldingTo = null;
        return null;
    }

    /// <summary>Yields to <paramref name="blocker"/>: backs away from a coming one, stands before a standing one; then re-plans with it stamped.</summary>
    private MovementIntent Yield(int tick, Vector2 ground, Vector2 dir, Fighter blocker, bool crouch)
    {
        if (YieldingTo != blocker)
        {
            YieldingTo = blocker;
            _yieldFrom = tick;
        }
        State = NavMoveState.Yielding;
        ResetProgress();
        if (tick - _yieldFrom >= YieldTicks)
        {
            _world.Nav.Stamp(blocker);
            YieldingTo = null;
            _replan = true;
            return Stand();
        }
        if (!blocker.Intent.Move.Moving || !Free(ground - dir * WaypointReach * 2, blocker, 0)) return Stand();
        _moved = true;
        return new MovementIntent(-dir, Walk: true, Crouch: crouch, Face: dir);
    }

    /// <summary>Whether a point is on a passable cell of its room's grid and no character but <paramref name="blocker"/> stands within <paramref name="clearance"/> of it.</summary>
    private bool Free(Vector2 point, Fighter blocker, float clearance)
    {
        var nav = _world.Nav;
        int room = Route!.Legs[Leg].Room;
        if ((nav.GridFor(room) ?? nav.Graph.Rooms[room].Grid) is { } grid)
        {
            if (!grid.TryCellAt(point, out int x, out int z) || grid[x, z] is NavCellType.Impassable or NavCellType.Danger) return false;
        }
        foreach (var f in _world.Combat.Fighters)
            if (f != _self && f != blocker && f.Collides
                && Vector2.Distance(f.Ground, point) < f.Controller.Shape.Radius + _self.Controller.Shape.Radius + 1) return false;
        return true;
    }

    /// <summary>Re-plan triggers (a)–(c); a small goal move within its room only moves the route's end.</summary>
    private bool MustReplan(Vector3 goal, int tick)
    {
        var nav = _world.Nav;
        var route = Route!;
        for (int i = Leg; i < route.Legs.Count; i++)
            if (nav.RoomVersion(route.Legs[i].Room) > route.Version) return true;   // (a)
        if (_refined && Waypoint < _waypoints.Count && OffSegment(_self.Ground) > OffRouteDistance) return true;   // (b)
        if (_replan) return true;   // after a yield: with the blocker stamped
        if (goal == _goal) return false;
        int room = nav.Locator.RoomAt(goal, _goalRoom);
        if (room != _goalRoom) return true;   // (c) it left the planned goal room
        float moved = Vector2.Distance(new Vector2(goal.X, goal.Z), new Vector2(_goal.X, _goal.Z));
        if (moved >= GoalMoveTolerance) return tick - _plannedAt >= GoalReplanTicks;
        MoveEnd(goal);
        return false;
    }

    /// <summary>A small goal move: the route's last leg ends at the new goal; walking the last room, its last waypoint moves too when the way there is clear.</summary>
    private void MoveEnd(Vector3 goal)
    {
        var route = Route!;
        var floor = goal with { Y = NavGraph.FloorAt(_world.Nav.Graph.Rooms[_goalRoom], new Vector2(goal.X, goal.Z)) };
        var legs = route.Legs.ToArray();
        legs[^1] = legs[^1] with { Crossing = floor };
        Route = route with { Legs = legs, Goal = floor };
        _goal = goal;
        if (Leg != legs.Length - 1 || !_refined) return;
        var end = new Vector2(goal.X, goal.Z);
        var start = Waypoint > 0 ? _waypoints[Waypoint - 1] : _from;
        var grid = _world.Nav.GridFor(_goalRoom) ?? _world.Nav.Graph.Rooms[_goalRoom].Grid;
        // As smoothing: the ray may cross cells as dear as the dearest of its ends and the old end (a near-wall goal).
        if (grid is null || Waypoint == _waypoints.Count - 1 && RoomGridSearch.RayClear(grid, start, end, EndCost(grid, start, _waypoints[^1], end), null))
            _waypoints[^1] = end;
        else _refined = false;
    }

    /// <summary>The dearest passable cell cost among the points' cells (0 if one is off the grid or impassable: no ray passes).</summary>
    private static float EndCost(NavGrid grid, Vector2 a, Vector2 b, Vector2 c) =>
        MathF.Min(MathF.Min(CellCost(grid, a), CellCost(grid, b)), CellCost(grid, c)) <= 0 ? 0
        : MathF.Max(MathF.Max(CellCost(grid, a), CellCost(grid, b)), CellCost(grid, c));

    /// <summary>The cost of the point's cell (0: off the grid or impassable).</summary>
    private static float CellCost(NavGrid grid, Vector2 point) =>
        grid.TryCellAt(point, out int x, out int z) && grid[x, z] != NavCellType.Impassable ? NavCells.Cost(grid[x, z]) : 0;

    /// <summary>Plans a route from where it stands; false: no route this tick (failed, or walking straight).</summary>
    private bool Plan(Vector3 goal, int tick)
    {
        var nav = _world.Nav;
        _plannedAt = tick;
        _goal = goal;
        var plan = nav.Planner.Plan(_self.Position, goal, _self, nav.RoomOf(_self));
        Plans++;
        nav.CountPlan(_self);
        if (plan.Failure is NavFailure.StartOutside or NavFailure.NoNavigation)
        {
            Route = null;
            State = NavMoveState.Straight;
            LastFailure = plan.Failure;
            return false;
        }
        if (plan.Route is not { } route)
        {
            Fail(plan.Failure, tick);
            return false;
        }
        Route = route;
        _replan = false;
        _goalRoom = route.Legs[^1].Room;
        Leg = 0;
        _refined = false;
        return true;
    }

    /// <summary>The grid waypoints of the current room, within the tick's budget; false: queued (it stands) or failed.</summary>
    private bool Refine(int tick)
    {
        var nav = _world.Nav;
        if (!nav.TryReserve(_self, tick))
        {
            State = NavMoveState.Planning;
            return false;
        }
        var status = nav.Planner.Refine(Route!, Leg, _self.Position, _self, nav.Search, _waypoints);
        nav.Release(_self, nav.Planner.RefineExpanded);
        if (status == NavSearchStatus.NoPath)
        {
            Fail(NavFailure.NoGridPath, tick);
            return false;
        }
        _refined = true;
        Waypoint = 0;
        _from = _self.Ground;
        ResetProgress();
        State = NavMoveState.Walking;
        return true;
    }

    private void Fail(NavFailure failure, int tick)
    {
        Route = null;
        _refined = false;
        _waypoints.Clear();
        State = NavMoveState.Failed;
        LastFailure = failure;
        PathErrors++;
        _retryAt = failure == NavFailure.NoProgress ? tick + 1 : tick + ProgressTicks;
        ResetProgress();
        PathError?.Invoke(failure);
    }

    private bool Reached(Vector2 ground, Vector2 waypoint)
    {
        if (Vector2.Distance(ground, waypoint) <= WaypointReach) return true;
        var segment = waypoint - _from;
        float length = segment.LengthSquared();
        return length > 1e-6f && Vector2.Dot(ground - _from, segment) >= length;   // passed it
    }

    private float OffSegment(Vector2 ground)
    {
        var a = _from;
        var d = _waypoints[Waypoint] - a;
        float t = d.LengthSquared() < 1e-12f ? 0 : Math.Clamp(Vector2.Dot(ground - a, d) / d.LengthSquared(), 0, 1);
        return Vector2.Distance(ground, a + d * t);
    }

    /// <summary>
    /// The straight walk of a character off the grid (<see cref="NavFailure.StartOutside"/>): to rejoin the graph, it stops
    /// at a ledge rather than walk off it (the grids that mark drops do not reach it here; the fight sweep saw gunmen run off
    /// balconies toward her). A level without navigation walks straight as ever, with no ground to ask.
    /// </summary>
    private MovementIntent Straight(Vector3 goal, bool walk, bool crouch)
    {
        var to = new Vector2(goal.X, goal.Z) - _self.Ground;
        if (_world.Nav.Available && to.LengthSquared() > 1e-6f)
        {
            var step = Vector2.Normalize(to) * GunAi.StepProbe;
            if (!_ground.Walkable(_self, _self.Position, _self.Position + new Vector3(step.X, 0, step.Y))) return Stand();
        }
        return Go(to, walk, crouch);
    }

    private MovementIntent Go(Vector2 to, bool walk, bool crouch)
    {
        float length = to.Length();
        _moved = length > 1e-4f;
        return _moved ? new MovementIntent(to / length, Walk: walk, Crouch: crouch) : Stand();
    }

    private MovementIntent Stand()
    {
        _moved = false;
        return MovementIntent.None;
    }

    private void ResetProgress()
    {
        _best = float.PositiveInfinity;
        _stall = 0;
    }

    /// <summary>
    /// The ruling "Wall runs": counts the ticks it moved (the last step's intent) into a wall (the controller's last
    /// move) without coming <see cref="ProgressDistance"/> closer to its waypoint; a step that is not the next tick's
    /// starts the count again.
    /// </summary>
    private void TrackWall(int tick)
    {
        bool consecutive = tick == _lastStep + 1;
        _lastStep = tick;
        var target = _refined && Waypoint < _waypoints.Count ? _waypoints[Waypoint] : new Vector2(_goal.X, _goal.Z);
        float distance = Vector2.Distance(_self.Ground, target);
        if (!consecutive || !_moved || !_self.Controller.LastMove.HitWall)
        {
            _wallTicks = 0;
            return;
        }
        if (_wallTicks++ == 0) _wallFrom = distance;
        if (_wallTicks < WallRunTicks || _wallFrom - distance >= ProgressDistance || _wallLogged) return;
        _wallLogged = true;
        WallRun?.Invoke();
    }
}
