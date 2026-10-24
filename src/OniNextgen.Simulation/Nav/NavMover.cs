using System.Numerics;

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
/// </summary>
public sealed class NavMover
{
    public const float WaypointReach = 2f, OffRouteDistance = 12f, GoalMoveTolerance = 8f, ProgressDistance = 2f;
    public const int ProgressTicks = 60, MaxPathErrors = 4, WallRunTicks = 60, GoalReplanTicks = 20;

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
    private bool _wallLogged, _moved;

    public NavMover(LevelWorld world, Fighter self)
    {
        _world = world;
        _self = self;
    }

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
    }

    /// <summary>Re-plan triggers (a)–(c); a small goal move within its room only moves the route's end.</summary>
    private bool MustReplan(Vector3 goal, int tick)
    {
        var nav = _world.Nav;
        var route = Route!;
        for (int i = Leg; i < route.Legs.Count; i++)
            if (nav.RoomVersion(route.Legs[i].Room) > route.Version) return true;   // (a)
        if (_refined && Waypoint < _waypoints.Count && OffSegment(_self.Ground) > OffRouteDistance) return true;   // (b)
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
        if (grid is null || Waypoint == _waypoints.Count - 1 && RoomGridSearch.RayClear(grid, start, end, 1, null)) _waypoints[^1] = end;
        else _refined = false;
    }

    /// <summary>Plans a route from where it stands; false: no route this tick (failed, or walking straight).</summary>
    private bool Plan(Vector3 goal, int tick)
    {
        var nav = _world.Nav;
        _plannedAt = tick;
        _goal = goal;
        var plan = nav.Planner.Plan(_self.Position, goal, _self, nav.RoomOf(_self));
        Plans++;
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

    private MovementIntent Straight(Vector3 goal, bool walk, bool crouch) => Go(new Vector2(goal.X, goal.Z) - _self.Ground, walk, crouch);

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
