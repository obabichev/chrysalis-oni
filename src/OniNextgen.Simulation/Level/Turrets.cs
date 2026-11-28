using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Simulation;

/// <summary>A turret in play (level-objects.md §7.2): <see cref="Turrets"/> turns, aims and fires it.</summary>
public sealed partial class TurretState
{
    internal readonly Particle?[] Slots;
    internal readonly Queue<Vector3> Seen = new();
    internal readonly Random Random;
    internal bool TimerRunning, WildShotDue;

    internal TurretState(LevelTurret turret)
    {
        Turret = turret;
        Slots = new Particle?[turret.Class?.Slots.Count ?? 0];
        Random = new SimRandom((int)turret.Object.ObjectId);
    }

    public LevelTurret Turret { get; }
    public TurretClass? Class => Turret.Class;
    public int Id => Turret.Object.TurretId;
    public Matrix4x4 Transform => Turret.Transform;

    /// <summary>Switched on (InitialActive, <c>turret_activate</c>, an ActivateTurret event): it looks, aims and fires.</summary>
    public bool Active { get; internal set; }

    /// <summary>The arm's turn about the turret's Y (radians; 0 = straight out along its +Z, within the class's limits).</summary>
    public float Azimuth { get; internal set; }

    /// <summary>The barrel's tilt toward the turret's +Y (radians, within the class's limits).</summary>
    public float Elevation { get; internal set; }

    /// <summary>The character it aims at; null when it sees nobody.</summary>
    public Fighter? Target { get; internal set; }

    /// <summary>Where it wants the shots to go this tick (the target's predicted pelvis); null without a target.</summary>
    public Vector3? AimPoint { get; internal set; }

    /// <summary>On target and shooting (Start sent to the slots).</summary>
    public bool Firing { get; internal set; }

    /// <summary>Ticks to the next shot.</summary>
    public int Cooldown { get; internal set; }

    /// <summary>Ticks left without a target before it switches off (R-TurretTimeout), counted from its activation (or the level's start) or its last target.</summary>
    public int TimeLeft { get; internal set; }

    /// <summary>Shots fired since the level began.</summary>
    public int ShotsFired { get; internal set; }

    /// <summary>The arm's matrix in the level (R-TurretPose).</summary>
    public Matrix4x4 ArmPose => Class is { } c
        ? Matrix4x4.CreateRotationY(Azimuth) * Matrix4x4.CreateTranslation(c.ArmTranslation) * Transform
        : Transform;

    /// <summary>The barrel's matrix in the level (R-TurretPose).</summary>
    public Matrix4x4 BarrelPose => Class is { } c
        ? Matrix4x4.CreateRotationX(-Elevation) * Matrix4x4.CreateTranslation(c.BarrelTranslation) * ArmPose
        : Transform;
}

/// <summary>
/// The level's turrets (TURR, level-objects.md §7.2): each tick in the Objects phase an active turret keeps or picks its
/// target (R-TurretTarget), turns its arm and barrel at the class's speeds within its limits (R-TurretTurn), fires its
/// particle slots as a weapon does while on target (R-TurretFire), and switches off after the class's timeout without a
/// target (R-TurretTimeout; an InitialActive turret's runs from the level's start), and sees nobody during a cutscene
/// (R-TurretCutscene). <c>turret_activate</c>, <c>turret_deactivate</c>, <c>turret_reset</c> and the
/// ActivateTurret and DeactivateTurret events act on every turret with the id. Turrets have no hit points: nothing
/// damages them (the data has no such field; shots stop at the base, which is level geometry).
/// </summary>
public sealed partial class Turrets : ILevelSystem
{
    /// <summary>R-TurretTarget: an active turret without a target looks for one every this many ticks.</summary>
    public const int ScanInterval = 5;

    private const float Tau = 2 * MathF.PI;

    private readonly LevelWorld _world;
    private readonly List<TurretState> _all = new();

    public Turrets(LevelWorld world)
    {
        _world = world;
        foreach (var t in world.Data.Objects.Turrets)
        {
            var state = new TurretState(t);
            _all.Add(state);
            Reset(state);
        }
        world.OnObjectEvent(ObjectEventType.ActivateTurret, (e, _) => Each(e.TargetId, Activate));
        world.OnObjectEvent(ObjectEventType.DeactivateTurret, (e, _) => Each(e.TargetId, Deactivate));
    }

    public IReadOnlyList<TurretState> All => _all;

    public void Register(CommandRegistry commands)
    {
        commands.Register("turret_activate", "turret_id:int", c => Command(c, Activate));
        commands.Register("turret_deactivate", "turret_id:int", c => Command(c, Deactivate));
        commands.Register("turret_reset", "turret_id:int", c => Command(c, Reset));
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Objects) return;
        foreach (var s in _all)
        {
            if (s.Class is not { } cls) continue;
            if (s.Active) Update(s, cls);
            else TurnTo(s, cls, 0, 0);   // back to rest
        }
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var s in _all)
        {
            hasher.Add((s.Active ? 1 : 0) | (s.Firing ? 2 : 0) | (s.TimerRunning ? 4 : 0));
            hasher.Add(s.Azimuth);
            hasher.Add(s.Elevation);
            hasher.Add(s.Target?.Id ?? 0);
            hasher.Add(s.TimeLeft);
            hasher.Add(s.ShotsFired);
        }
    }

    /// <summary>On: the timeout starts, so a turret set off that sees nobody stops again (R-TurretTimeout).</summary>
    private void Activate(TurretState s)
    {
        if (s.Class is not { } cls) return;
        s.TimerRunning = true;
        s.TimeLeft = cls.Timeout;
        s.Active = true;
    }

    /// <summary>Off: firing stops, the slot particles go (BackgroundFxStop); it turns back to rest.</summary>
    private void Deactivate(TurretState s)
    {
        LoseTarget(s);
        Send(s, E.BackgroundFxStop);
        foreach (var slot in s.Slots)
            if (slot is { Alive: true }) _world.Combat.Particles.Kill(slot, raiseDie: false);
        Array.Clear(s.Slots);
        s.Active = false;
        s.TimerRunning = false;
    }

    /// <summary>
    /// The load state: at rest, off, or on per InitialActive as by an activation, so its timeout runs from here
    /// (R-TurretTimeout): one that sees nobody is off after it, until a laser or a script sets it off again.
    /// </summary>
    private void Reset(TurretState s)
    {
        Deactivate(s);
        s.Azimuth = s.Elevation = 0;
        s.Cooldown = 0;
        if ((s.Turret.Object.Flags & TurretFlags.InitialActive) != 0) Activate(s);
    }

    /// <summary>Makes the slot particles of a turret that has none (the first active tick; a class missing from the library stays null).</summary>
    private void GoLive(TurretState s, TurretClass cls)
    {
        var particles = _world.Combat.Particles;
        for (int i = 0; i < s.Slots.Length; i++)
        {
            var c = particles.Library.Find(cls.Slots[i].ClassName);
            s.Slots[i] = c is null ? null : particles.Create(c, s.Transform.Translation, Quaternion.Identity, Vector3.Zero, null, slot: true);
        }
        Send(s, E.BackgroundFxStart);
    }

    private void Update(TurretState s, TurretClass cls)
    {
        if (s.Slots.Length > 0 && s.Slots.All(p => p is null)) GoLive(s, cls);
        Look(s, cls);
        if (s.Target is { } target)
        {
            s.TimerRunning = true;
            s.TimeLeft = cls.Timeout;
            s.AimPoint = Predict(s, cls, target);
            var (azimuth, elevation) = Angles(s, cls, s.AimPoint.Value);
            TurnTo(s, cls, azimuth, elevation);
        }
        else
        {
            s.AimPoint = null;
            if (s.TimerRunning && --s.TimeLeft <= 0)
            {
                Deactivate(s);
                return;
            }
        }
        Place(s);
        Fire(s, cls);
    }

    /// <summary>
    /// R-TurretTarget: keeps a target it can still see, else the nearest visible one every <see cref="ScanInterval"/>
    /// ticks. R-TurretCutscene: during a cutscene it sees nobody (it lets go of its target, and its timeout runs).
    /// </summary>
    private void Look(TurretState s, TurretClass cls)
    {
        if (_world.Cutscene.InCutscene)
        {
            if (s.Target is not null) LoseTarget(s);
            return;
        }
        if (s.Target is { } kept && Sees(s, cls, kept)) return;
        if (s.Target is not null) LoseTarget(s);
        if ((_world.Tick + (int)s.Turret.Object.ObjectId) % ScanInterval != 0) return;
        Fighter? best = null;
        float bestDistance = float.MaxValue;
        foreach (var f in _world.Combat.Fighters)
        {
            float distance = Vector3.DistanceSquared(f.Position, s.Transform.Translation);
            if (distance >= bestDistance || !Sees(s, cls, f)) continue;
            best = f;
            bestDistance = distance;
        }
        if (best is null) return;
        s.Target = best;
        s.WildShotDue = !cls.NoWildShots;
    }

    /// <summary>A living character of a targeted team, inside the turret's limits, with nothing solid in the way.</summary>
    private bool Sees(TurretState s, TurretClass cls, Fighter f)
    {
        if (!f.Alive || !Targets(s.Turret.Object.TeamMask, f.Team)) return false;
        var point = LineOfSight.Pelvis(f);
        var (azimuth, elevation) = Angles(s, cls, point);
        if (!InLimits(azimuth, cls.MinAzimuth, cls.MaxAzimuth) || elevation < cls.MinElevation || elevation > cls.MaxElevation) return false;
        return _world.Combat.Level.Cast(s.BarrelPose.Translation, point) is null;
    }

    /// <summary>The team mask: bit = team number (0x1 Konoko, 0x20 RogueKonoko, …).</summary>
    public static bool Targets(uint teamMask, int team) => team is >= 0 and < 32 && (teamMask & (1u << team)) != 0;

    private static bool InLimits(float azimuth, float min, float max) =>
        azimuth >= min && azimuth <= max || azimuth + Tau >= min && azimuth + Tau <= max || azimuth - Tau >= min && azimuth - Tau <= max;

    /// <summary>The arm and barrel angles that point the barrel at a level point, azimuth in (−π, π].</summary>
    private static (float Azimuth, float Elevation) Angles(TurretState s, TurretClass cls, Vector3 point)
    {
        Matrix4x4.Invert(s.Transform, out var inverse);
        var d = Vector3.Transform(point, inverse) - cls.ArmTranslation - cls.BarrelTranslation;
        return (MathF.Atan2(d.X, d.Z), MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z)));
    }

    /// <summary>
    /// R-TurretPredict: the pelvis as it was PredictDelayFrames ago, led by its velocity averaged over PredictVelocityFrames
    /// for that delay plus the flight at PredictionSpeed (units per second), times PredictAmount.
    /// </summary>
    private static Vector3 Predict(TurretState s, TurretClass cls, Fighter target)
    {
        int keep = Math.Max(1, cls.PredictDelayFrames + cls.PredictVelocityFrames + 1);
        s.Seen.Enqueue(LineOfSight.Pelvis(target));
        while (s.Seen.Count > keep) s.Seen.Dequeue();
        var seen = s.Seen.ToArray();
        int last = Math.Max(0, seen.Length - 1 - cls.PredictDelayFrames);
        var point = seen[last];
        if (last == 0) return point;
        var velocity = (seen[last] - seen[0]) / last;
        float flight = cls.PredictionSpeed > 0 ? Vector3.Distance(point, s.BarrelPose.Translation) / (cls.PredictionSpeed / 60f) : 0;
        return point + velocity * (cls.PredictDelayFrames + flight) * cls.PredictAmount;
    }

    /// <summary>R-TurretTurn: each angle moves toward its goal by at most the class speed; the limits hold, the azimuth goes the way they allow.</summary>
    private static void TurnTo(TurretState s, TurretClass cls, float azimuth, float elevation)
    {
        float best = float.MaxValue, goal = s.Azimuth;
        foreach (float candidate in new[] { azimuth, azimuth + Tau, azimuth - Tau })
        {
            float clamped = Math.Clamp(candidate, cls.MinAzimuth, cls.MaxAzimuth);
            float off = MathF.Abs(clamped - candidate) * 1000 + MathF.Abs(clamped - s.Azimuth);
            if (off < best) (best, goal) = (off, clamped);
        }
        s.Azimuth += Math.Clamp(goal - s.Azimuth, -cls.HorizontalSpeed, cls.HorizontalSpeed);
        float tilt = Math.Clamp(elevation, cls.MinElevation, cls.MaxElevation);
        s.Elevation += Math.Clamp(tilt - s.Elevation, -cls.VerticalSpeed, cls.VerticalSpeed);
    }

    /// <summary>The slots at the barrel: every slot at its matrix; the shot slot turned onto the aim, with its aim error (R-TurretFire).</summary>
    private void Place(TurretState s)
    {
        var particles = _world.Combat.Particles;
        var barrel = s.BarrelPose;
        for (int i = 0; i < s.Slots.Length; i++)
        {
            if (s.Slots[i] is not { Alive: true } p) continue;
            var m = s.Class!.Slots[i].Transform * barrel;
            if (s.Class.Slots[i].Owner == 0 && s.AimPoint is { } aim) m = Aimed(s, m, aim);
            var y = new Vector3(m.M21, m.M22, m.M23);
            var z = new Vector3(m.M31, m.M32, m.M33);
            particles.Place(p, m.Translation, ParticleMath.Frame(y, z));
            p.Inaccuracy = 1;
            p.SweepOrigin = barrel.Translation;
        }
    }

    /// <summary>
    /// The shot slot's matrix with its +Y on the aim point, when that is near the barrel's line (<see cref="Weapon.MaxAimTurn"/>):
    /// the wild first shot pushes the point aside by StartleMissAngle × distance (at most StartleMissDistance), and every
    /// shot leaves within BestAimingAngle.
    /// </summary>
    private static Matrix4x4 Aimed(TurretState s, Matrix4x4 m, Vector3 aim)
    {
        var cls = s.Class!;
        var y = Vector3.Normalize(new Vector3(m.M21, m.M22, m.M23));
        var to = aim - m.Translation;
        if (to.LengthSquared() < 1e-6f) return m;
        float distance = to.Length();
        if (s.WildShotDue)
        {
            var side = Vector3.Cross(to / distance, Vector3.UnitY);
            if (side.LengthSquared() > 1e-6f)
                to += Vector3.Normalize(side) * MathF.Min(cls.StartleMissAngle * distance, cls.StartleMissDistance);
        }
        var wanted = Vector3.Normalize(to);
        var offAxis = Vector3.Cross(wanted, Vector3.UnitY);
        if (offAxis.LengthSquared() > 1e-6f)
        {
            float error = cls.BestAimingAngle * (2 * s.Random.NextSingle() - 1);
            float roll = Tau * s.Random.NextSingle();
            var axis = Vector3.Transform(Vector3.Normalize(offAxis), Quaternion.CreateFromAxisAngle(wanted, roll));
            wanted = Vector3.Transform(wanted, Quaternion.CreateFromAxisAngle(axis, error));
        }
        return Vector3.Dot(wanted, y) >= MathF.Cos(Weapon.MaxAimTurn) ? Weapon.Turned(m, y, wanted) : m;
    }

    /// <summary>R-TurretFire: while the barrel's line passes within AimRadius of the aim point it fires: Start, then Pulse to every slot each shot delay.</summary>
    private void Fire(TurretState s, TurretClass cls)
    {
        if (s.Cooldown > 0 && --s.Cooldown == 0) Send(s, E.DelayStop);
        bool onTarget = s.AimPoint is { } aim && Miss(s, aim) <= (s.Firing ? 2 : 1) * cls.AimRadius;
        if (onTarget != s.Firing)
        {
            s.Firing = onTarget;
            Send(s, onTarget ? E.Start : E.Stop);
        }
        if (!s.Firing || s.Cooldown > 0) return;
        Send(s, E.Pulse);
        s.ShotsFired++;
        s.WildShotDue = false;
        s.Cooldown = cls.Slots.Where(c => c.Owner == 0).Select(c => c.ShotDelay).DefaultIfEmpty(0).Max();
        if (s.Cooldown > 0) Send(s, E.DelayStart);
        // R-TurretNoise: the firing mode's AI sound radius from the barrel; nobody caused it, so hearers learn the place only.
        _world.Noise.Noise(new AiNoise(AiSoundType.Gunshot, s.BarrelPose.Translation, cls.AiSoundRadius, null, null, 0, AiNoiseSource.Gunfire));
    }

    /// <summary>How far the barrel's line (its +Z from the pivot) passes from a point; infinite when the point is behind it.</summary>
    private static float Miss(TurretState s, Vector3 point)
    {
        var barrel = s.BarrelPose;
        var to = point - barrel.Translation;
        var along = Vector3.Normalize(new Vector3(barrel.M31, barrel.M32, barrel.M33));
        float ahead = Vector3.Dot(to, along);
        return ahead <= 0 ? float.PositiveInfinity : (to - along * ahead).Length();
    }

    private void LoseTarget(TurretState s)
    {
        s.Target = null;
        s.AimPoint = null;
        s.Seen.Clear();
        if (!s.Firing) return;
        s.Firing = false;
        Send(s, E.Stop);
    }

    private void Send(TurretState s, E e)
    {
        foreach (var p in s.Slots)
            if (p is { Alive: true }) _world.Combat.Particles.Send(p, e);
    }

    private void Each(int id, Action<TurretState> action)
    {
        foreach (var s in _all)
            if (s.Id == id) action(s);
    }

    /// <summary>Applies the command to every turret with the id; an id the level lacks is a missing object (R-MissingIds).</summary>
    private CommandResult Command(CommandContext call, Action<TurretState> action)
    {
        if (!_all.Any(s => s.Id == call.Int(0))) call.Missing("turret", call.Int(0).ToString());
        Each(call.Int(0), action);
        return CommandResult.Done();
    }
}
