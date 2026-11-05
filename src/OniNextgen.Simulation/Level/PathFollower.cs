using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// One character's walk along a patrol path (scripted-characters.md §4, §6; R-Path, R-Move, R-Arrive, R-Guard; spec
/// §7.3 and the ruling "Routes"). Instant points (movement mode, lock-in, loops, script starts, looks and scans) run and
/// fall through in the same tick; blocking points (moves, pauses, guards, waiting scripts) hold the path until they are
/// done. Between points the character follows a route (R-Nav, <see cref="NavMover"/>, made on its first move): rooms,
/// grid waypoints, re-plans; the route's end counts as arrival (a goal in blocked cells ends at the nearest free cell);
/// <see cref="NavMover.MaxPathErrors"/> path errors on one point skip it (<see cref="PathSkipped"/>, the original's
/// patrol rule). Where there is no route to follow (a level without navigation, a character outside every room) it walks
/// or runs straight at the target with the normal controller and its wall sliding, and when it has not come 2 units
/// closer in 120 ticks the point is skipped at once (<see cref="Unstuck"/>; 5a's rule, kept only there). A point whose
/// flag the level lacks is skipped with a missing-object warning. Looks, glances and scans are instant no-ops (no head
/// aim exists in 5a): a guard turns to its flag's facing and waits.
/// </summary>
public sealed partial class PathFollower
{
    /// <summary>R-Arrive: MoveTo, MoveAndFace, Guard and a 0 distance arrive within this many units (ours).</summary>
    public const float ArriveDistance = 4f;

    /// <summary>The ruling "Routes": less progress than <see cref="StuckProgress"/> units in this many ticks skips the point.</summary>
    public const int StuckTicks = 120;

    public const float StuckProgress = 2f;

    /// <summary>A guard or face point is turned once the facing is this close to the flag's (radians).</summary>
    public const float FacingTolerance = 0.01f;

    private readonly IReadOnlyDictionary<int, FlagObject> _flags;
    private int _wait = -1;
    private bool _started, _arrived, _turned;
    private ScriptTask? _task;
    private float _best = float.PositiveInfinity;
    private int _stuck;

    public PathFollower(PatrolPath path, IReadOnlyDictionary<int, FlagObject> flags)
    {
        Path = path;
        _flags = flags;
    }

    public PatrolPath Path { get; private set; }

    /// <summary>The route follower of the current move (null before the first move, and on a level without navigation).</summary>
    public NavMover? Nav { get; private set; }

    /// <summary>The point being worked on.</summary>
    public int Index { get; private set; }

    /// <summary>The path ran past its last point, hit a Stop, or looped through instant points only.</summary>
    public bool Finished { get; private set; }

    /// <summary>IgnorePlayer (22) is set: the character is locked into the path and reacts to nothing (R-StandIn).</summary>
    public bool LockedIn { get; private set; }

    /// <summary>How the character moves between points (path type 7 and <c>ai2_setmovementmode</c>).</summary>
    public PathMovementMode Mode { get; set; }

    /// <summary>The current face or guard point's flag has been reached (it turns, then waits).</summary>
    public bool Arrived => _arrived;

    /// <summary>Ticks left of the current pause, guard or fire wait (−1: none running; a guard of 0 frames never starts one).</summary>
    public int WaitLeft => _wait;

    /// <summary>R-FireFlag: this tick she aims at this point and fires, within this many degrees to either side (null: not at a fire point).</summary>
    public (Vector3 At, float Spread)? Firing { get; private set; }

    /// <summary>For the labels: <c>path patrol_56 #3</c>.</summary>
    public string Activity => Finished ? $"path {Path.Name} done" : $"path {Path.Name} #{Index}";

    /// <summary>
    /// A point was skipped because the character made no progress towards it walking straight (the path and the point's
    /// index): only where it has no route (5a's rule).
    /// </summary>
    public event Action<PatrolPath, int>? Unstuck;

    /// <summary>A point was skipped after <see cref="NavMover.MaxPathErrors"/> path errors (the path and the point's index).</summary>
    public event Action<PatrolPath, int>? PathSkipped;

    /// <summary>The route follower logged a wall run on the current point (the ruling "Wall runs").</summary>
    public event Action? WallRun;

    /// <summary>
    /// One tick of the path for <paramref name="self"/>: runs the instant points, then works on the blocking one and
    /// returns how to move this tick (nothing once finished).
    /// </summary>
    public MovementIntent Step(LevelWorld world, Fighter self)
    {
        Firing = null;
        for (int run = 0; !Finished; run++)
        {
            if (Ended(world, run)) break;
            var point = Path.Points[Index];
            if (Instant(world, self, point)) continue;
            switch (point.Type)
            {
                case PathPointType.WaitScript:
                    if (!_started)
                    {
                        _started = true;
                        _task = world.RunEvent(ScriptName(point.Value), self, "path");   // missing: finished at once
                    }
                    if (_task is { Alive: true }) return MovementIntent.None;
                    Next();
                    continue;
                case PathPointType.Pause:
                    if (Wait(point.Frames)) return MovementIntent.None;
                    Next();
                    continue;
                case PathPointType.MoveToPoint:
                    if (Move(world, self, point.Point, ArriveDistance) is { } toPoint) return toPoint;
                    continue;
                case PathPointType.MoveThroughPoint:
                    if (Move(world, self, point.Point, Distance(point)) is { } throughPoint) return throughPoint;
                    continue;
                case PathPointType.FaceToFlagAndFire:
                    // R-FireFlag: from where she stands, towards the flag's place (not its rotation), for the frames.
                    if (FlagFor(world, point) is { } aimed && Wait(point.Frames))
                    {
                        Firing = (aimed.Position + new Vector3(0, self.Controller.PelvisHeight, 0), point.Angle);
                        var to = new Vector2(aimed.Position.X, aimed.Position.Z) - self.Ground;
                        return new MovementIntent(Vector2.Zero, Face: to.LengthSquared() > 1e-4f ? Vector2.Normalize(to) : null);
                    }
                    Next();
                    continue;
                default:
                    // MoveToFlag, MoveAndFaceFlag, Guard, MoveNearFlag, MoveThroughFlag.
                    if (FlagFor(world, point) is not { } flag)
                    {
                        Next();
                        continue;
                    }
                    if (FlagPoint(world, self, point, flag) is { } intent) return intent;
                    continue;
            }
        }
        return MovementIntent.None;
    }

    /// <summary>
    /// Runs the instant points up to the next blocking one without working on it, so <see cref="LockedIn"/> and
    /// <see cref="Mode"/> are current before the brain decides whether to fight.
    /// </summary>
    public void RunInstant(LevelWorld world, Fighter self)
    {
        for (int run = 0; !Finished && !Ended(world, run); run++)
            if (!Instant(world, self, Path.Points[Index])) return;
    }

    /// <summary>
    /// The path goes on after an interruption (a fight): with ReturnToNearest at the movement point nearest to
    /// <paramref name="from"/>, else at the point it left; the point's waits and progress start again.
    /// </summary>
    public void Resume(Vector2 from)
    {
        if (Finished) return;
        if (Path.ReturnToNearest)
        {
            int best = -1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < Path.Points.Count; i++)
            {
                if (Target(Path.Points[i]) is not { } target) continue;
                float d = Vector2.Distance(from, new Vector2(target.X, target.Z));
                if (d < bestDistance) (best, bestDistance) = (i, d);
            }
            if (best >= 0) Index = best;
        }
        ResetPoint();
    }

    /// <summary>
    /// Past the end, or round the whole path through instant points only in this tick (the original aborts that as
    /// endless, with a warning): the path is finished.
    /// </summary>
    private bool Ended(LevelWorld world, int run)
    {
        if (Index < Path.Points.Count && run <= Path.Points.Count) return false;
        if (Index < Path.Points.Count)
            world.Log.Report(new BslDiagnostic(BslSeverity.Warning, Origin, $"path {Path.Name} loops without moving"));
        Finished = true;
        return true;
    }

    /// <summary>Runs <paramref name="point"/> if it is an instant one (false: it blocks).</summary>
    private bool Instant(LevelWorld world, Fighter self, PathPoint point)
    {
        switch (point.Type)
        {
            case PathPointType.Stop:
                Finished = true;
                return true;
            case PathPointType.MovementMode:
                if (Enum.IsDefined((PathMovementMode)point.Value)) Mode = (PathMovementMode)point.Value;
                Next();
                return true;
            case PathPointType.IgnorePlayer:
                LockedIn = point.Value != 0;
                Next();
                return true;
            case PathPointType.Loop:
                Jump(0);
                return true;
            case PathPointType.LoopFrom:
                int target = Math.Clamp(point.Value, 0, Path.Points.Count - 1);
                Jump(target == Index ? Index + 1 : target);
                return true;
            case PathPointType.StartScript:
                world.RunEvent(ScriptName(point.Value), self, "path");
                Next();
                return true;
            case PathPointType.LookAtFlag or PathPointType.LookAtPoint or PathPointType.StopLooking or PathPointType.LockFacing
                or PathPointType.FreeFacing or PathPointType.GlanceAtFlagFor or PathPointType.Scan or PathPointType.StopScanning:
                Next();   // no head aim in 5a
                return true;
            default:
                return false;
        }
    }

    /// <summary>A flag point: walk to the flag until within its distance; face and guard points then turn and wait.</summary>
    private MovementIntent? FlagPoint(LevelWorld world, Fighter self, PathPoint point, FlagObject flag)
    {
        bool faces = point.Type is PathPointType.MoveAndFaceFlag or PathPointType.Guard;
        float distance = point.Type is PathPointType.MoveNearFlag or PathPointType.MoveThroughFlag ? Distance(point) : ArriveDistance;
        if (!_arrived)
        {
            int index = Index;
            if (Move(world, self, flag.Position, distance, advance: !faces) is { } move) return move;
            // Not a face point, or skipped as stuck: the path has moved on and the next point starts unarrived.
            if (!faces || Index != index) return null;
            _arrived = true;   // a face or guard point stays arrived while the stop slides it a little further
        }
        if (!_turned)
        {
            float diff = Wrap(flag.Facing - self.Facing);
            if (MathF.Abs(diff) > FacingTolerance) return new MovementIntent(Vector2.Zero, Face: new Vector2(MathF.Sin(flag.Facing), MathF.Cos(flag.Facing)));
            _turned = true;
        }
        if (point.Type == PathPointType.MoveAndFaceFlag)
        {
            Next();
            return null;
        }
        // R-Guard: 0 frames guards for ever.
        if (point.Type == PathPointType.Guard && point.Frames == 0) return MovementIntent.None;
        if (Wait(point.Frames)) return MovementIntent.None;
        Next();
        return null;
    }

    /// <summary>
    /// R-Move: towards <paramref name="target"/> until within <paramref name="distance"/> (horizontally) or at the route's
    /// end; then, when <paramref name="advance"/>, the next point (null: the caller goes on in this tick). On a route it
    /// skips the point after <see cref="NavMover.MaxPathErrors"/> path errors; walking straight, when stuck.
    /// </summary>
    private MovementIntent? Move(LevelWorld world, Fighter self, Vector3 target, float distance, bool advance = true)
    {
        var to = new Vector2(target.X, target.Z) - self.Ground;
        float d = to.Length();
        if (d <= distance)
        {
            if (advance) Next();
            return null;
        }
        if (Mode == PathMovementMode.Stop) return MovementIntent.None;
        if (world.Nav.Available)
        {
            if (Gait(self, out bool walking, out bool crouching) is { } crouchFirst) return crouchFirst;
            if (Nav is null)
            {
                Nav = new NavMover(world, self);
                Nav.WallRun += () => WallRun?.Invoke();
            }
            var routed = Nav.Step(target, distance, walking, crouching);
            switch (Nav.State)
            {
                case NavMoveState.Arrived:
                    if (advance) Next();
                    return null;
                case NavMoveState.Failed when Nav.PathErrors >= NavMover.MaxPathErrors:
                    int skipped = Index;
                    Next();
                    PathSkipped?.Invoke(Path, skipped);
                    return null;
                case not NavMoveState.Straight:
                    return routed;
            }
        }
        else world.Nav.WarnUnavailable(world.NameOf(self));
        // Straight (5a, the ruling "Path errors": no navigation or outside every room): the unstick rule.
        if (d < _best - StuckProgress || float.IsPositiveInfinity(_best))
        {
            _best = d;
            _stuck = 0;
        }
        else if (++_stuck >= StuckTicks)
        {
            int index = Index;
            Next();
            Unstuck?.Invoke(Path, index);
            return null;
        }
        if (Gait(self, out bool walk, out bool crouch) is { } first) return first;
        return new MovementIntent(to / d, Walk: walk, Crouch: crouch);
    }

    /// <summary>
    /// Walk or run, crouched or not, by the movement mode; the crouch-only intent while it must crouch before moving
    /// (null: it may move).
    /// </summary>
    private MovementIntent? Gait(Fighter self, out bool walk, out bool crouch)
    {
        walk = Mode is PathMovementMode.ByAlertLevel or PathMovementMode.Walk or PathMovementMode.WalkNoAim or PathMovementMode.Creep;
        // Creep and crouch move crouched when the class can (strikers have no crouch walk: they walk upright).
        crouch = Mode is (PathMovementMode.Crouch or PathMovementMode.Creep)
                 && self.Moves.Candidates(AnimationState.Crouch, walk ? AnimationType.CrouchWalk : AnimationType.CrouchRun,
                     self.Controller.Varient).Count > 0;
        // Crouch first, then move: a crouch pressed while moving would be a forward roll (movement.md §6).
        if (crouch && CharacterController.Group(self.Controller.State) is not (CharacterController.StateGroup.Crouched
                or CharacterController.StateGroup.CrouchMoving))
            return new MovementIntent(Vector2.Zero, Crouch: true);
        return null;
    }

    /// <summary>
    /// A pursuit's moving goal (ruling "Following" (c)): the current move point's position becomes
    /// <paramref name="point"/> without starting the point again, so its route adapts instead of being planned anew.
    /// </summary>
    internal void Retarget(Vector3 point)
    {
        if (Index >= Path.Points.Count || Path.Points[Index].Type is not (PathPointType.MoveToPoint or PathPointType.MoveThroughPoint)) return;
        var points = Path.Points.ToArray();
        points[Index] = points[Index] with { Point = point };
        Path = Path with { Points = points };
        _best = float.PositiveInfinity;
        _stuck = 0;
    }

    /// <summary>The point's flag, or a missing-object warning (R-Move: level 1's flag 19).</summary>
    private FlagObject? FlagFor(LevelWorld world, PathPoint point)
    {
        if (_flags.TryGetValue(point.Flag, out var flag)) return flag;
        world.Log.Missing("flag", point.Flag.ToString(CultureInfo.InvariantCulture), Origin);
        return null;
    }

    /// <summary>Counts a wait of <paramref name="frames"/> ticks down; true while it lasts.</summary>
    private bool Wait(int frames)
    {
        if (_wait < 0) _wait = Math.Max(0, frames);
        if (_wait == 0) return false;
        _wait--;
        return true;
    }

    private Vector3? Target(PathPoint point) => point.Type switch
    {
        PathPointType.MoveToPoint or PathPointType.MoveThroughPoint => point.Point,
        PathPointType.MoveToFlag or PathPointType.MoveAndFaceFlag or PathPointType.Guard or PathPointType.MoveNearFlag
            or PathPointType.MoveThroughFlag => _flags.TryGetValue(point.Flag, out var f) ? f.Position : null,
        _ => null,
    };

    private SourcePos Origin => new($"path {Path.Name}", Index);

    private void Next() => Jump(Index + 1);

    private void Jump(int index)
    {
        Index = index;
        ResetPoint();
    }

    private void ResetPoint()
    {
        _wait = -1;
        _started = _arrived = _turned = false;
        _task = null;
        _best = float.PositiveInfinity;
        _stuck = 0;
        Nav?.Reset();
    }

    /// <summary>MoveNear/MoveThrough: their distance, 0 meaning arrival (R-Arrive).</summary>
    private static float Distance(PathPoint point) => point.Distance > 0 ? point.Distance : ArriveDistance;

    /// <summary>Path script points call <c>patrolscriptNNNN</c> (four digits, zero-padded).</summary>
    public static string ScriptName(int number) => $"patrolscript{number.ToString("D4", CultureInfo.InvariantCulture)}";

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a <= -MathF.PI) a += 2 * MathF.PI;
        return a;
    }
}
