using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>Why the walk harness's player did not walk to a target (level-completion.md §5).</summary>
public enum WalkGapKind
{
    /// <summary>The navigation has no route there (a jump, a climb or a drop a player might make; a place off the grid).</summary>
    NoRoute,

    /// <summary>She walked a route and stopped making progress (geometry in the way, a ledge she cannot get onto).</summary>
    Stuck,

    /// <summary>A door on the way stayed shut, or the only route goes through a locked door.</summary>
    Door,

    /// <summary>She fell farther than a fall she survives (R-FallDamage), or into a volume that kills.</summary>
    Fell,

    /// <summary>She got to the spot and the target did not take (a volume she was not inside, a console she could not use).</summary>
    Unreachable,
}

/// <summary>One target the walk harness's player did not walk to: when, what, why, from where and where she was then.</summary>
public readonly record struct WalkGap(int Tick, string Target, WalkGapKind Kind, Vector3 From, Vector3 At, Vector3 Goal, string Detail)
{
    public static string Name(WalkGapKind kind) => kind switch
    {
        WalkGapKind.NoRoute => "noroute",
        WalkGapKind.Stuck => "stuck",
        WalkGapKind.Door => "door",
        WalkGapKind.Fell => "fell",
        _ => "unreachable",
    };
}

/// <summary>How a walk to one target ended (<see cref="HarnessWalker.Outcome"/>).</summary>
public enum WalkOutcome { Walking, Arrived, Gone, Gap }

/// <summary>
/// The walk mode of the level completion harness (<see cref="ObjectiveDriver.Walk"/>, scripts/walk-levels-check.sh): she walks
/// to one target with the player's own controls (the move keys relative to a camera turned along her way, the walk key at
/// doors, the use key at Manual doors, jump), along the AI navigation's route with its door rules (<see cref="NavMover"/>,
/// which steers; it does not open Manual doors for her). When she stops making progress (<see cref="StuckTicks"/>), or the
/// route fails <see cref="NavMover.MaxPathErrors"/> times, she tries, in turn: a step back, a running jump toward her next
/// waypoint, a new route, and a straight run at the target (jumping when a wall stops her; it lasts while she comes closer,
/// until <see cref="DirectStuckTicks"/> without). Progress is coming closer in a straight line or along the route (the route
/// left, measured every <see cref="RouteCheck"/> ticks). Then, or when the time budget
/// (<see cref="BaseBudget"/> + <see cref="TicksPerUnit"/> per unit of route) runs out, the walk is a <see cref="Gap"/>.
/// A target with no route at all is run at straight when it is within <see cref="DirectRange"/>, else a gap at once. A
/// landing from higher than her lethal fall height is a gap (<see cref="WalkGapKind.Fell"/>): the harness keeps her alive.
/// Where the navigation has no way (none at all, off the grid, its route's end not in the target, or stuck on it) she follows a
/// way over the level's geometry (<see cref="GeoRoute"/>: walks, standing jumps up, safe drops), once per walk.
/// Off the grid (a roof, a crate) she first runs to the nearest spot on it (<see cref="OnGrid"/>). A straight run (and a recovery
/// jump) never goes over an edge deeper than her safe fall (<see cref="Drop"/>): a player does not jump off a roof to get somewhere.
/// The walker only gives input; the driver kills, skips and does the target's action.
/// </summary>
public sealed class HarnessWalker
{
    /// <summary>Ticks without coming <see cref="ProgressStep"/> units closer to the target before she tries the next recovery.</summary>
    public const int StuckTicks = 240;

    public const float ProgressStep = 4;

    /// <summary>The walk's budget: this many ticks plus <see cref="TicksPerUnit"/> per unit of route (she runs about 1.5 units a tick).</summary>
    public const int BaseBudget = 900;

    public const float TicksPerUnit = 2.5f;

    /// <summary>A target without a route within this distance (units) is run at straight.</summary>
    public const float DirectRange = 120;

    /// <summary>The step back, the jump (jump key held) and the run after it, in ticks.</summary>
    public const int BackTicks = 20, JumpTicks = 20, JumpRunTicks = 40;

    /// <summary>How often the route left is measured (ticks).</summary>
    public const int RouteCheck = 30;

    /// <summary>A straight run ends once it has come no closer for this long (ticks).</summary>
    public const int DirectStuckTicks = 120;

    /// <summary>Ticks without coming nearer before she tries the use key on a Manual door she faces.</summary>
    public const int DoorUseAfter = 30;

    /// <summary>Ticks in the air after which the walk is a fall (a jump lasts about a second).</summary>
    public const int AirTicks = 180;

    /// <summary>How long she runs for the grid from off it before the route takes over anyway (ticks).</summary>
    public const int JoinTicks = 300;

    private enum Phase { Route, Back, Jump, Direct, Join, Geo }

    private readonly LevelWorld _world;
    private readonly Fighter _her;
    private readonly NavMover _mover;
    private readonly Func<bool> _arrived, _gone;
    private readonly Func<string?> _deadly;
    private readonly Func<Vector3, bool> _safe;
    private readonly float? _route;
    private readonly string _noRoute = "";
    private readonly List<string> _drops = new();
    private readonly bool _throughLocked;
    private Phase _phase;
    private bool _settled;
    private int _settle;
    private int _air, _ticks, _budget, _phaseTicks, _sinceBest, _recoveries, _doorTicks;
    private float _best = float.PositiveInfinity, _yaw;
    private DoorState? _door;
    private float _bestRoute = float.PositiveInfinity;
    private Vector3? _firstTrouble, _join;
    private readonly List<string> _tried = new();
    private List<Vector3>? _geo;
    private int _geoIndex, _geoStuck, _jumpHold;
    private bool _geoTried, _geoJumped;

    /// <param name="deadly">The deadly volume she is in now (its name), or null: a walk into one is a fall.</param>
    /// <param name="doorBlind">A planner that crosses every door (null: none): tells a route only through locked doors from none.</param>
    /// <param name="safe">Whether a drop from a spot meets no volume that kills (null: every spot is).</param>
    public HarnessWalker(LevelWorld world, Fighter her, Vector3 goal, string target, Func<bool> arrived, Func<bool> gone,
        Func<string?> deadly, NavPlanner? doorBlind, Func<Vector3, bool>? safe = null)
    {
        (_world, _her, Goal, Target, _arrived, _gone, _deadly) = (world, her, goal, target, arrived, gone, deadly);
        _safe = safe ?? (_ => true);
        From = her.Position;
        _last = her.Position;
        StartTick = world.Tick;
        _yaw = YawOf(new Vector2(goal.X - her.Position.X, goal.Z - her.Position.Z));
        _mover = new NavMover(world, her) { OpensManualDoors = false, IgnoresOtherFloorDoors = true };
        float straight = Vector3.Distance(her.Position, goal);
        // A level without navigation: the mover walks straight at it (as an AI does there).
        _route = world.Nav.Available ? world.Nav.PathDistance(her.Position, goal, ObjectiveDriver.RouteLimit, her) : straight;
        if (_route is null && world.Nav.Available)
        {
            var failure = world.Nav.Planner.Plan(her.Position, goal, her).Failure;
            _noRoute = failure == NavFailure.None ? "a route longer than the limit" : failure.ToString();
            if (failure == NavFailure.NoRoute && doorBlind?.Plan(her.Position, goal, null).Route is { } blind)
            {
                // The doors on a route that crosses every door, which the movement rules do not let her through now.
                var shut = blind.Legs.Where(l => l.Exit >= 0 && !NavPlanner.DoorLets(world.Nav.Graph, l.Exit))
                    .Select(l => world.Nav.Graph.DoorOn(l.Exit)).OfType<DoorState>()
                    .Select(d => $"{d.Id}{(d.Locked ? " locked" : d.Jammed ? " jammed" : "")} at {d.Door.Object.Position.X:0},{d.Door.Object.Position.Y:0},{d.Door.Object.Position.Z:0}")
                    .Distinct().ToList();
                _throughLocked = true;
                _noRoute = shut.Count > 0 ? "doors " + string.Join("; ", shut) : "NoRoute";
            }
            if (failure == NavFailure.StartOutside)
            {
                // Off the grid (a roof, a crate she was put on): first to the nearest spot on it she can walk or safely drop to,
                // else the mover walks straight until it is on the grid (as an AI does).
                _join = OnGrid(world, her.Position);
                _route = _join is { } join && world.Nav.PathDistance(join, goal, ObjectiveDriver.RouteLimit, her) is { } rest
                    ? Vector3.Distance(her.Position, join) + rest
                    : straight;
            }
        }
        _budget = BaseBudget + (int)((_route ?? straight) * TicksPerUnit);
        if (_join is not null && _route is not null) _phase = Phase.Join;
        else if (_route is not null && !(world.Nav.Available && world.Nav.Locator.RoomAt(her.Position) < 0)) _phase = Phase.Route;
        else if (TryGeo(_route is null ? "no navigation route" : "off the grid"))
        {
            // The navigation has no way: one over the level's geometry (walks, jumps up, safe drops).
            _recoveries = 4;
        }
        else if (_route is not null)
        {
            // Off the grid with no spot on it near: a straight run (that stops at edges), not the mover's.
            _phase = Phase.Direct;
            _recoveries = 4;
            _tried.Add("straight run (off the grid)");
        }
        else if (straight <= DirectRange)
        {
            _phase = Phase.Direct;
            _recoveries = 4;
            _tried.Add("straight run (no route)");
        }
        else Fail(_throughLocked ? WalkGapKind.Door : WalkGapKind.NoRoute,
            (_throughLocked ? "the only route is through a door she may not pass" : $"no route ({_noRoute})") +
            $"; no way over the geometry either ({(GeoExpanded > GeoRoute.MaxExpanded ? "the search's bound reached" : $"all {GeoExpanded} spots she reaches searched")})");
    }

    public Vector3 Goal { get; }
    public string Target { get; }
    public Vector3 From { get; private set; }
    public int StartTick { get; }

    /// <summary>The route length when she set off (null: none).</summary>
    public float? Route => _route;

    public WalkOutcome Outcome { get; private set; }
    public WalkGap? Gap { get; private set; }

    /// <summary>The ticks she walked (not those the scripts held her).</summary>
    public int Ticks => _ticks;

    /// <summary>Where she first needed a recovery (null: never).</summary>
    public Vector3? Trouble => _firstTrouble;

    /// <summary>The recoveries she tried (empty: the route was walked as planned).</summary>
    public IReadOnlyList<string> Tried => _tried;

    /// <summary>What the walk is doing, for a trace: the phase, the mover's state, room and waypoint, the door it waits at, the ticks since progress.</summary>
    public string State =>
        $"{_phase.ToString().ToLowerInvariant()} {_mover.State.ToString().ToLowerInvariant()} leg {_mover.Leg}/{_mover.Route?.Legs.Count ?? 0} room {(_mover.Route is { } r && _mover.Leg < r.Legs.Count ? r.Legs[_mover.Leg].Room : -1)} " +
        $"wp {_mover.Waypoint}/{_mover.Waypoints.Count}{(_mover.Waypoint < _mover.Waypoints.Count ? $" ({_mover.Waypoints[_mover.Waypoint].X:0},{_mover.Waypoints[_mover.Waypoint].Y:0})" : "")} " +
        $"door {(_mover.WaitingFor is { } w ? $"{w.Id} {w.Phase.ToString().ToLowerInvariant()} frame {w.Frame}{(w.Locked ? " locked" : "")}{(w.Jammed ? " jammed" : "")} {Vector3.Distance(w.Door.Object.Position, _her.Position):0} away" : "-")} errors {_mover.PathErrors} {_mover.LastFailure} since {_sinceBest} best {_best:0}";

    /// <summary>
    /// One tick of walking: her input (<paramref name="idle"/> once the walk is over). The camera turns toward the way at most
    /// <see cref="MaxTurn"/> a tick, as a mouse does (a snap of the camera makes an armed run strafe off its line); while the way is
    /// more than <see cref="TurnSlow"/> off the camera she walks; and she does not move on where her own motion carries her over
    /// an edge.
    /// </summary>
    public PlayerInput Step(PlayerInput idle)
    {
        var want = Want(idle);
        var motion = new Vector2(_her.Position.X - _last.X, _her.Position.Z - _last.Z);
        _last = _her.Position;
        if (Outcome != WalkOutcome.Walking) return want;
        _camera ??= want.CameraYaw;
        float delta = Wrap(want.CameraYaw - _camera.Value);
        _camera = _camera.Value + Math.Clamp(delta, -MaxTurn, MaxTurn);
        var input = want with { CameraYaw = _camera.Value };
        if (MathF.Abs(delta) > TurnSlow && input.Forward > 0) input = input with { Walk = true };
        if (input.Forward > 0 && !input.Jump && motion.Length() > 0.3f && Drop(motion, NearEdge)) input = input with { Forward = 0, Right = 0 };
        return input;
    }

    /// <summary>The most the camera turns in a tick (radians), and how far off the way it may be before she walks.</summary>
    public const float MaxTurn = 0.15f, TurnSlow = 0.6f;

    private float? _camera;
    private Vector3 _last;

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a < -MathF.PI) a += 2 * MathF.PI;
        return a;
    }

    private PlayerInput Want(PlayerInput idle)
    {
        if (Outcome != WalkOutcome.Walking) return idle;
        if (_gone())
        {
            Outcome = WalkOutcome.Gone;
            return idle;
        }
        if (_arrived())
        {
            Outcome = WalkOutcome.Arrived;
            return idle;
        }
        var c = _her.Controller;
        if (!_settled)
        {
            // She sets off from a floor: in the air at the start (the harness moved her before, or a cutscene left her falling),
            // she first comes down; that fall is not the walk's.
            if (!c.OnFloor && ++_settle < AirTicks) return idle with { CameraYaw = _yaw };
            _settled = true;
            From = _her.Position;
            if (_settle > 0) return idle with { CameraYaw = _yaw };   // she just came down: that landing is not the walk's
        }
        _ticks++;
        if (c.JustLanded && c.LastFallHeight > c.Settings.Air.LethalFallHeight)
            return Fail(WalkGapKind.Fell, $"fell {c.LastFallHeight:0} units (lethal above {c.Settings.Air.LethalFallHeight:0})", idle);
        if (c.JustLanded && c.LastFallHeight > c.Settings.Air.SafeFallHeight && _drops.Count < 3)
            _drops.Add($"dropped {c.LastFallHeight:0} units to {_her.Position.X:0},{_her.Position.Y:0},{_her.Position.Z:0}");
        _air = c.OnFloor ? 0 : _air + 1;
        if (_air > AirTicks) return Fail(WalkGapKind.Fell, $"fell and did not land within {AirTicks} ticks", idle);
        if (_deadly() is { } volume) return Fail(WalkGapKind.Fell, $"walked into deadly volume {volume}", idle);
        if (_ticks > _budget) return Fail(Classify(), $"out of time ({_budget} ticks)", idle);
        float distance = Vector3.Distance(_her.Position, Goal);
        if (distance < _best - ProgressStep)
        {
            _best = distance;
            _sinceBest = 0;
        }
        else _sinceBest++;
        _phaseTicks++;
        // A Manual door she faces, shut, that the route does not know (a door on no navigation connection), once she stops coming
        // nearer: the use key, as a player presses it at a door in front of her. One she may not open is remembered for the gap's reason.
        if (_sinceBest > DoorUseAfter && _world.Doors.ManualDoorFor(_her) is { Phase: DoorPhase.Closed } facing && _mover.WaitingFor != facing)
        {
            if (_door != facing) (_door, _doorTicks) = (facing, 0);
            _doorTicks++;
            if (facing.Manual && facing.CanOpen(_her) && c.OnFloor && _ticks % 8 < 2) return idle with { CameraYaw = _yaw, Use = true };
        }
        switch (_phase)
        {
            case Phase.Back:
                if (_phaseTicks > BackTicks) To(Phase.Route);
                return idle with { Forward = -1, CameraYaw = _yaw };
            case Phase.Jump:
                if (_phaseTicks > JumpTicks + JumpRunTicks) To(Phase.Route);
                return idle with { Forward = 1, CameraYaw = _yaw, Jump = _phaseTicks <= JumpTicks };
            case Phase.Direct:
                if (_sinceBest >= DirectStuckTicks) return Recover(idle);
                return Straight(Goal, idle);
            case Phase.Geo:
                return Geo(idle);
            case Phase.Join:
                var j = _join!.Value;
                if (_phaseTicks > JoinTicks || _world.Nav.Locator.RoomAt(_her.Position) >= 0
                    || new Vector2(j.X - _her.Position.X, j.Z - _her.Position.Z).Length() < NavMover.WaypointReach)
                {
                    To(Phase.Route);
                    _sinceBest = 0;
                    return idle with { CameraYaw = _yaw };
                }
                return Straight(j, idle);
        }
        var intent = _mover.Step(Goal, NavMover.WaypointReach, walk: false, crouch: false);
        // Along a route that winds away from the target, a shorter route left is progress too (asked every RouteCheck ticks).
        if (_ticks % RouteCheck == 0 && _world.Nav.PathDistance(_her.Position, Goal, ObjectiveDriver.RouteLimit, _her) is { } left)
        {
            if (left < _bestRoute - ProgressStep)
            {
                _bestRoute = left;
                _sinceBest = 0;
            }
        }
        if (_mover.WaitingFor is { } door)
        {
            _door = door;
            _doorTicks++;
        }
        if (_mover.PathErrors >= NavMover.MaxPathErrors || _sinceBest >= StuckTicks) return Recover(idle);
        if (_mover.State == NavMoveState.Arrived)
        {
            // The route's end is not inside the target (a volume's floor off the grid): the last stretch over the geometry, else straight.
            _firstTrouble ??= _her.Position;
            _recoveries = Math.Max(_recoveries, 4);
            if (!TryGeo("from the route's end"))
            {
                _tried.Add("straight from the route's end");
                To(Phase.Direct);
            }
            return idle;
        }
        if (_mover.State == NavMoveState.Straight) return Straight(Goal, idle);   // off the grid: her edge-safe straight run
        if (intent.Moving)
        {
            _yaw = YawOf(intent.Direction);
            // The route's cells at an edge are passable by the data (level-completion.md §4.4): she walks where a drop deeper than
            // her safe fall lies ahead, and does not step over it (no progress: a recovery, then the geometry's way).
            if (Drop(intent.Direction, NearEdge)) return idle with { CameraYaw = _yaw };
            bool edge = Drop(intent.Direction);
            return idle with { Forward = MathF.Min(1, intent.Direction.Length()), CameraYaw = _yaw, Walk = intent.Walk || edge, Crouch = intent.Crouch };
        }
        if (_mover.WaitingFor is { Manual: true, Phase: DoorPhase.Closed } manual && intent.Face is { } face)
        {
            // A Manual door: she turns to it (the mouse) and presses the use key.
            _yaw = YawOf(face);
            return idle with { CameraYaw = _yaw, MouseTurn = true, Use = _ticks % 4 < 2 && _world.Doors.ManualDoorFor(_her) == manual };
        }
        return idle with { CameraYaw = _yaw };
    }

    /// <summary>The camera yaw (Godot's convention) whose forward is <paramref name="direction"/> (Oni x, z).</summary>
    public static float YawOf(Vector2 direction) =>
        direction.LengthSquared() < 1e-8f ? 0 : MathF.Atan2(-direction.X, -direction.Y);

    private PlayerInput Recover(PlayerInput idle)
    {
        _firstTrouble ??= _her.Position;
        _recoveries++;
        _sinceBest = 0;
        switch (_recoveries)
        {
            case 1:
                if (Drop(-new Vector2(-MathF.Sin(_yaw), -MathF.Cos(_yaw))))
                {
                    _tried.Add("no step back (an edge)");
                    return Recover(idle);
                }
                _tried.Add("step back");
                To(Phase.Back);
                break;
            case 2:
                var to = _mover.Waypoint < _mover.Waypoints.Count ? _mover.Waypoints[_mover.Waypoint] - _her.Ground
                    : new Vector2(Goal.X - _her.Position.X, Goal.Z - _her.Position.Z);
                if (Drop(to) || Drop(to, HopReach))
                {
                    // A jump that way would go over an edge: she does not take it.
                    _tried.Add("no jump (an edge)");
                    return Recover(idle);
                }
                _yaw = YawOf(to);
                _tried.Add("jump");
                To(Phase.Jump);
                break;
            case 3:
                _tried.Add("new route");
                _mover.Reset();
                To(Phase.Route);
                break;
            case 4:
                if (TryGeo("stuck on the route")) break;
                _tried.Add("straight run");
                To(Phase.Direct);
                break;
            default:
                return Fail(Classify(), "no progress after " + string.Join(", ", _tried), idle);
        }
        return idle with { CameraYaw = _yaw };
    }

    /// <summary>
    /// A way over the level's geometry to the target (<see cref="GeoRoute"/>), tried once per walk: true when there is one (she
    /// follows it from now on, with a budget for its length).
    /// </summary>
    private bool TryGeo(string why)
    {
        if (_geoTried) return false;
        _geoTried = true;
        var c = _her.Controller;
        var way = GeoRoute.Find(_world.Combat.Level, c.Shape, c.Shape.Bottom, SafeDrop, _her.Position, Goal, GeoReach, _safe, out int expanded);
        GeoExpanded = expanded;
        if (way is null)
        {
            _tried.Add($"no way over the geometry ({why}, {expanded} spots)");
            return false;
        }
        _geo = way;
        (_geoIndex, _geoStuck, _geoJumped) = (1, 0, false);
        float length = 0;
        for (int i = 1; i < way.Count; i++) length += Vector3.Distance(way[i - 1], way[i]);
        _budget = Math.Max(_budget, _ticks + BaseBudget + (int)(length * TicksPerUnit * 1.5f));
        _tried.Add($"way over the geometry ({why}, {way.Count} spots, {length:0} units)");
        UsedGeo = true;
        To(Phase.Geo);
        return true;
    }

    /// <summary>How near the target the geometry's way ends (units).</summary>
    public const float GeoReach = 4;

    /// <summary>She followed a way over the geometry (not the navigation's).</summary>
    public bool UsedGeo { get; private set; }

    /// <summary>The spots the last geometry search looked at.</summary>
    public int GeoExpanded { get; private set; }

    /// <summary>
    /// One tick along the geometry's way: she runs at its next spot, jumps (the key held) where it rises more than a step, and
    /// tries one more jump when a spot does not come nearer; at its end, the last stretch is straight.
    /// </summary>
    private PlayerInput Geo(PlayerInput idle)
    {
        var way = _geo!;
        var c = _her.Controller;
        float stepUp = c.Shape.Bottom;
        while (_geoIndex < way.Count && new Vector2(way[_geoIndex].X - _her.Position.X, way[_geoIndex].Z - _her.Position.Z).Length() < 4
               && MathF.Abs(way[_geoIndex].Y - _her.Position.Y) < 10)
        {
            _geoIndex++;
            (_sinceBest, _geoStuck) = (0, 0);
        }
        if (_geoIndex >= way.Count)
        {
            To(Phase.Direct);
            return Straight(Goal, idle);
        }
        var next = way[_geoIndex];
        var to = new Vector2(next.X - _her.Position.X, next.Z - _her.Position.Z);
        _yaw = YawOf(to);
        if (++_geoStuck > GeoStuckTicks)
        {
            if (_geoJumped) return Recover(idle);
            (_geoJumped, _geoStuck, _jumpHold) = (true, 0, JumpTicks);
        }
        if (_jumpHold == 0 && c.OnFloor && next.Y > _her.Position.Y + stepUp + 0.5f && to.Length() < 10) _jumpHold = JumpTicks;
        bool jump = _jumpHold > 0;
        if (_jumpHold > 0) _jumpHold--;
        // At a walk: the way keeps to floors within her safe drop, and a run's momentum would carry her past its spots over an edge.
        return idle with { Forward = 1, CameraYaw = _yaw, Jump = jump, Walk = !jump };
    }

    /// <summary>Ticks without reaching the next spot of the geometry's way before one jump, and again before she gives it up.</summary>
    public const int GeoStuckTicks = 150;

    /// <summary>The height she drops at most on her own way (her safe fall: a player does not jump off farther).</summary>
    private float SafeDrop => _her.Controller.Settings.Air.SafeFallHeight;

    /// <summary>
    /// A straight run at <paramref name="at"/>: not over an edge with a drop deeper than her safe fall (she stands instead); a jump
    /// when a wall stops her (a crate, a step a player would hop).
    /// </summary>
    private PlayerInput Straight(Vector3 at, PlayerInput idle)
    {
        var way = new Vector2(at.X - _her.Position.X, at.Z - _her.Position.Z);
        _yaw = YawOf(way);
        if (Drop(way)) return idle with { CameraYaw = _yaw };
        var c = _her.Controller;
        // Only where a jump lands on a floor within her safe drop (a crate, a step), never over a railing at an edge.
        bool hop = c.OnFloor && c.LastMove.HitWall && _phaseTicks % 40 < 20 && !Drop(way, HopReach);
        return idle with { Forward = 1, CameraYaw = _yaw, Jump = hop };
    }

    /// <summary>
    /// Whether a step of <paramref name="reach"/> units (default <see cref="EdgeProbe"/>) along <paramref name="way"/> meets an edge:
    /// no floor within her safe drop there, or a drop from there into a volume that kills.
    /// </summary>
    private bool Drop(Vector2 way, float reach = EdgeProbe)
    {
        if (way.LengthSquared() < 1e-6f || !_her.Controller.OnFloor) return false;
        var level = _world.Combat.Level;
        var dir = Vector2.Normalize(way);
        var shape = _her.Controller.Shape;
        // Spots along the way: each needs a floor from a step up to her safe drop below, unless her body is stopped before it (a
        // crate's or a ledge's face, a railing: she meets it, and a hop may take her up), and a drop from it must meet no volume
        // that kills.
        for (float t = reach / 3; t <= reach + 1e-3f; t += reach / 3)
        {
            var spot = _her.Position + new Vector3(dir.X * t, 0, dir.Y * t);
            var moved = level.Move(_her.Position, spot - _her.Position, shape);
            if (Vector2.Distance(new Vector2(moved.Position.X, moved.Position.Z), new Vector2(spot.X, spot.Z)) > 0.5f) return false;
            if (level.FindFloor(spot, StepProbe, SafeDrop) is not { } y || !_safe(spot with { Y = y + 1 })) return true;
        }
        return false;
    }

    /// <summary>A floor this far above her feet still counts as level with her (a step; units).</summary>
    public const float StepProbe = 6;

    /// <summary>An edge this near ahead (units) stops her on the navigation's route.</summary>
    public const float NearEdge = 6;

    /// <summary>Where a running jump comes down, about (units ahead).</summary>
    public const float HopReach = 32;

    /// <summary>How far ahead an edge is looked for, and how high above her feet a floor ahead still counts (a crate she hops onto).</summary>
    public const float EdgeProbe = 20, ClimbProbe = 40;

    /// <summary>
    /// The nearest spot on the navigation grid (inside a room) within <see cref="JoinRange"/> units of <paramref name="at"/> that she
    /// can run to in a straight line without a drop deeper than her safe fall on the way, or null (none, or no navigation).
    /// </summary>
    public static Vector3? OnGrid(LevelWorld world, Vector3 at)
    {
        var nav = world.Nav;
        if (!nav.Available) return null;
        if (nav.Locator.RoomAt(at) >= 0) return at;
        var level = world.Combat.Level;
        float safe = world.Player?.Controller.Settings.Air.SafeFallHeight ?? 45;
        for (float r = 8; r <= JoinRange; r += 8)
            for (int k = 0; k < 16; k++)
            {
                float a = k * MathF.PI / 8;
                var dir = new Vector3(MathF.Sin(a), 0, MathF.Cos(a));
                var spot = at + dir * r;
                if (level.FindFloor(spot, ClimbProbe, safe) is not { } y) continue;
                var floor = spot with { Y = y };
                if (nav.Locator.RoomAt(floor) < 0) continue;
                bool clear = true;
                float last = at.Y;
                for (float t = 4; t < r && clear; t += 4)
                {
                    var p = at + dir * t;
                    if (level.FindFloor(p with { Y = last }, ClimbProbe, safe) is { } f) last = f;
                    else clear = false;
                }
                if (clear) return floor;
            }
        return null;
    }

    /// <summary>How far from off the grid a spot on it is looked for (units).</summary>
    public const float JoinRange = 64;

    private void To(Phase phase)
    {
        _phase = phase;
        _phaseTicks = 0;
    }

    /// <summary>Why she did not get there: no route, a door, at the spot without the target taking, or stuck on the way.</summary>
    private WalkGapKind Classify()
    {
        if (_route is null) return _throughLocked ? WalkGapKind.Door : WalkGapKind.NoRoute;
        if (_door is not null && _doorTicks >= 120) return WalkGapKind.Door;
        if (_mover.LastFailure == NavFailure.DoorShut) return WalkGapKind.Door;
        var flat = new Vector2(Goal.X - _her.Position.X, Goal.Z - _her.Position.Z);
        if (flat.Length() < 8 && MathF.Abs(Goal.Y - _her.Position.Y) < 15) return WalkGapKind.Unreachable;
        if (_mover.LastFailure is NavFailure.NoRoute or NavFailure.GoalOutside or NavFailure.NoGridPath && _mover.Route is null) return WalkGapKind.NoRoute;
        return WalkGapKind.Stuck;
    }

    private PlayerInput Fail(WalkGapKind kind, string detail, PlayerInput idle)
    {
        Fail(kind, detail);
        return idle;
    }

    private void Fail(WalkGapKind kind, string detail)
    {
        string more = _door is { } door ? $"; waited at door {door.Id} ({(door.Locked ? "locked" : door.Jammed ? "jammed" : door.Phase.ToString().ToLowerInvariant())}) {_doorTicks} ticks" : "";
        if (_route is null && _noRoute.Length > 0 && !detail.Contains(_noRoute, StringComparison.Ordinal)) more += $"; no route: {_noRoute}";
        if (_mover.LastFailure != NavFailure.None) more += $"; last path error {_mover.LastFailure}";
        if (_drops.Count > 0) more += "; " + string.Join(", ", _drops);
        Gap = new WalkGap(_world.Tick, Target, kind, From, _her.Position, Goal, detail + more);
        Outcome = WalkOutcome.Gap;
        _mover.Reset();
    }

    /// <summary>The walk is given up from outside (the driver stops it): the mover lets go of the doors it shunned.</summary>
    public void Abandon() => _mover.Reset();
}
