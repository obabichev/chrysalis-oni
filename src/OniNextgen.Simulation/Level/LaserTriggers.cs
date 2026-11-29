using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// A laser trigger in play (level-objects.md §7): <see cref="LaserTriggers"/> moves its emitters along the class's sweep
/// animation and casts their beams. Each emitter has its own fractional animation frame; <see cref="Sweep"/> is the
/// first one's.
/// </summary>
public sealed partial class LaserTriggerState
{
    internal readonly float[] Frames;
    internal readonly int[] Steps;
    internal int ChangeIn;
    private readonly List<(Vector3 From, Vector3 To)> _beams = new();

    internal LaserTriggerState(LevelLaserTrigger trigger)
    {
        Trigger = trigger;
        int emitters = Math.Clamp(trigger.Object.EmitterCount, 1, LaserTriggers.MaxEmitters);
        Frames = new float[emitters];
        Steps = new int[emitters];
        Transform = LevelObjects.Transform(trigger.Object.Position, trigger.Object.Rotation);
    }

    public LevelLaserTrigger Trigger { get; }
    public int Id => Trigger.Object.TriggerId;

    /// <summary>The trigger's own matrix (position and rotation); emitters are posed in it.</summary>
    public Matrix4x4 Transform { get; }

    /// <summary>Switched on (<c>trig_activate</c>, InitiallyActive): it sweeps and casts beams.</summary>
    public bool Active { get; internal set; }

    /// <summary>Not hidden (<c>trig_show</c>/<c>trig_hide</c>): a hidden laser draws nothing and trips nothing.</summary>
    public bool Visible { get; internal set; } = true;

    /// <summary>The beams are on (TimeOn/TimeOff blink them; always on without times).</summary>
    public bool LaserOn { get; internal set; } = true;

    /// <summary>Animation frames per tick (the TRIG speed × <c>trig_speed</c>'s factor).</summary>
    public float Speed { get; internal set; }

    /// <summary>The first emitter's animation frame.</summary>
    public float Sweep => Frames[0];

    /// <summary>Every emitter's animation frame (fractional; an emitter is posed at the whole frame).</summary>
    public IReadOnlyList<float> EmitterFrames => Frames;

    /// <summary>
    /// This tick's beams in level space, each from its emitter to where it stops (a wall, the player, or 500 units). While a
    /// skip runs (nothing is drawn) a beam that misses her runs its full 500 units, walls or not.
    /// </summary>
    public IReadOnlyList<(Vector3 From, Vector3 To)> Beams => _beams;

    /// <summary>A beam is broken by the player: the trigger has fired and waits until every beam is clear.</summary>
    public bool Tripped { get; internal set; }

    /// <summary>Emitter <paramref name="i"/>'s matrix in the level at its current frame.</summary>
    public Matrix4x4 EmitterPose(int i) =>
        Trigger.Class?.Animation is { } sweep ? sweep.PoseIn(Transform, (int)Frames[i]) : Transform;

    internal List<(Vector3 From, Vector3 To)> BeamList => _beams;
}

/// <summary>
/// The level's laser triggers (TRIG, level-objects.md §7) [L]. Reset (at load and by <c>trig_reset</c>): the emitters
/// spread over the sweep animation (frame of emitter i = (frames / count × i + start × (frames − 1)) mod (frames − 1);
/// the last frame for a start of 1), running backwards with Reverse, active per InitiallyActive, not tripped. Each tick
/// in the Objects phase an active trigger advances every emitter by its speed (ping-pong turns back at the ends, else it
/// wraps), counts down its TimeOn/TimeOff blink, and while active, visible and on casts each emitter's beam: from the
/// class's emitter position along its direction (posed by the sweep frame in the trigger's matrix) for up to
/// <see cref="BeamLength"/> units against the level; only the player breaks a beam (her body nearer than the wall).
/// Breaking it fires once (<see cref="Tripped"/>, the event list with the player) until no beam touches her.
/// </summary>
public sealed partial class LaserTriggers : ILevelSystem
{
    public const float BeamLength = 500f;
    public const int MaxEmitters = 32;

    /// <summary>While a skip runs, a beam passing farther than this from her body (units) casts no ray against the level.</summary>
    public const float SkipMargin = 0.5f;

    private readonly LevelWorld _world;
    private readonly List<LaserTriggerState> _all = new();

    public LaserTriggers(LevelWorld world)
    {
        _world = world;
        foreach (var t in world.Data.Objects.LaserTriggers)
        {
            var state = new LaserTriggerState(t);
            _all.Add(state);
            Reset(state);
        }
        world.OnObjectEvent(ObjectEventType.ActivateTrigger, (e, _) => Each(e.TargetId, s => Activate(s, true)));
        world.OnObjectEvent(ObjectEventType.DeactivateTrigger, (e, _) => Each(e.TargetId, s => Activate(s, false)));
    }

    public IReadOnlyList<LaserTriggerState> All => _all;

    /// <summary>Raised when a beam is broken (before the event list runs).</summary>
    public event Action<LaserTriggerState>? Tripped;

    public void Register(CommandRegistry commands)
    {
        commands.Register("trig_activate", "trigger_id:int", c => Command(c, s => Activate(s, true)));
        commands.Register("trig_deactivate", "trigger_id:int", c => Command(c, s => Activate(s, false)));
        commands.Register("trig_reset", "trigger_id:int", c => Command(c, Reset));
        commands.Register("trig_show", "trigger_id:int", c => Command(c, s => s.Visible = true));
        commands.Register("trig_hide", "trigger_id:int", c => Command(c, s => s.Visible = false));
        commands.Register("trig_speed", "trigger_id:int volume:float",
            c => Command(c, s => s.Speed = Math.Clamp(s.Trigger.Object.Speed, 0, 100) * c.Float(1)));
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Objects) return;
        foreach (var s in _all)
        {
            Update(s);
            Cast(s);
        }
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var s in _all)
        {
            hasher.Add((s.Active ? 1 : 0) | (s.Visible ? 2 : 0) | (s.LaserOn ? 4 : 0) | (s.Tripped ? 8 : 0));
            hasher.Add(s.Speed);
            hasher.Add(s.ChangeIn);
            foreach (float frame in s.Frames) hasher.Add(frame);
        }
    }

    private static void Activate(LaserTriggerState s, bool on)
    {
        s.Active = on;
        if (!on) return;
        s.LaserOn = true;
        s.ChangeIn = s.Trigger.Object.TimeOn > 0 || s.Trigger.Object.TimeOff > 0 ? s.Trigger.Object.TimeOn : 0;
    }

    private static void Reset(LaserTriggerState s)
    {
        var o = s.Trigger.Object;
        s.Speed = Math.Clamp(o.Speed, 0, 100);
        if (s.Trigger.Class?.Animation is { } sweep)
        {
            int frames = sweep.FrameCount, count = s.Frames.Length;
            float start = Math.Clamp(o.StartPosition, 0, 1), space = (float)frames / count;
            for (int i = 0; i < count; i++)
            {
                s.Frames[i] = start >= 1 ? frames - 1 : frames > 1 ? (space * i + start * (frames - 1)) % (frames - 1) : 0;
                s.Steps[i] = (o.Flags & LaserTriggerFlags.Reverse) != 0 ? -1 : 1;
            }
        }
        s.Tripped = false;
        s.LaserOn = true;
        s.ChangeIn = o.TimeOn > 0 || o.TimeOff > 0 ? o.TimeOn : 0;
        s.Active = (o.Flags & LaserTriggerFlags.InitiallyActive) != 0;
    }

    /// <summary>The sweep (active triggers) and the blink.</summary>
    private static void Update(LaserTriggerState s)
    {
        var o = s.Trigger.Object;
        if (s.Active && s.Trigger.Class?.Animation is { } sweep)
        {
            int frames = sweep.FrameCount;
            bool pingPong = (o.Flags & LaserTriggerFlags.PingPong) != 0;
            for (int i = 0; i < s.Frames.Length; i++)
            {
                s.Frames[i] += s.Steps[i] * s.Speed;
                if (s.Frames[i] >= frames)
                {
                    if (pingPong) (s.Frames[i], s.Steps[i]) = (frames - 1, -1);
                    else s.Frames[i] = 0;
                }
                if (s.Frames[i] < 0)
                {
                    if (pingPong) (s.Frames[i], s.Steps[i]) = (0, 1);
                    else s.Frames[i] = frames - 1;
                }
            }
        }
        if (s.ChangeIn > 0) s.ChangeIn--;
        else if (o.TimeOn > 0 || o.TimeOff > 0)
        {
            if (s.LaserOn && o.TimeOff > 0) (s.LaserOn, s.ChangeIn) = (false, o.TimeOff);
            else if (!s.LaserOn && o.TimeOn > 0) (s.LaserOn, s.ChangeIn) = (true, o.TimeOn);
        }
    }

    /// <summary>The beams of an active, visible, lit trigger and the player test; clear beams re-arm it.</summary>
    private void Cast(LaserTriggerState s)
    {
        s.BeamList.Clear();
        if (!s.Active || !s.Visible || !s.LaserOn || s.Trigger.Class is not { } cls) return;
        bool hit = false;
        for (int i = 0; i < s.Frames.Length; i++)
        {
            var pose = s.EmitterPose(i);
            var from = Vector3.Transform(cls.EmitterPosition, pose);
            var direction = Vector3.TransformNormal(cls.EmitterDirection, pose);
            if (direction.LengthSquared() < 1e-12f) continue;
            var to = from + Vector3.Normalize(direction) * BeamLength;
            var player = _world.Player is { Alive: true } alive ? alive : null;
            // While a skip runs no beam is drawn, so the wall is only asked about a beam that may touch her: one that
            // misses her body over its whole length misses it short of any wall too (the margin covers the rounding of
            // a shorter beam's direction). The trips, the only thing a beam changes, are the played ones.
            if (_world.Cutscene.Skipping && (player is null || SweptSpheres.First(from, to, SkipMargin, player.HitSpheres()) is null))
            {
                s.BeamList.Add((from, to));
                continue;
            }
            if (_world.Combat.Level.Cast(from, to) is { } wall) to = wall.Point;
            if (player is not null && SweptSpheres.First(from, to, 0, player.HitSpheres()) is { } body)
            {
                to = Vector3.Lerp(from, to, body.Fraction);
                hit = true;
            }
            s.BeamList.Add((from, to));
        }
        if (!hit)
        {
            s.Tripped = false;
            return;
        }
        if (s.Tripped) return;
        s.Tripped = true;
        Tripped?.Invoke(s);
        _world.RunEvents(s.Trigger.Object.Events, _world.Player, $"trigger {s.Id}");
    }

    private void Each(int id, Action<LaserTriggerState> action)
    {
        foreach (var s in _all)
            if (s.Id == id) action(s);
    }

    /// <summary>Applies the command to every trigger with the id; an id the level lacks is a missing object (R-MissingIds).</summary>
    private CommandResult Command(CommandContext call, Action<LaserTriggerState> action)
    {
        if (!_all.Any(s => s.Id == call.Int(0))) call.Missing("laser trigger", call.Int(0).ToString());
        Each(call.Int(0), action);
        return CommandResult.Done();
    }
}
