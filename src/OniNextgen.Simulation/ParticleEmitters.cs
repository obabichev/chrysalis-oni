using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>The state of one emitter of a particle (docs/formats/particles.md §5).</summary>
public sealed partial class EmitterState
{
    /// <summary>Rate-driven emission runs (InitiallyOn, EmitActivate; off by EmitDeactivate or the threshold).</summary>
    public bool On { get; internal set; }

    /// <summary>R-EmitAccum: ticks (or units moved, for the Distance rate) not yet spent on an emission.</summary>
    public float Accumulator { get; internal set; }

    /// <summary>Emissions since the emitter was last turned on (copies count once).</summary>
    public int Count { get; internal set; }

    /// <summary>The last particle this emitter created (KillLastEmitted, SuperBallTrigger, links to emitter n).</summary>
    public Particle? LastEmitted { get; internal set; }

    /// <summary>The Random rate's next interval in ticks (NaN: not drawn yet).</summary>
    internal float NextInterval { get; set; } = float.NaN;

    /// <summary>Where the particle was when the Distance rate last measured.</summary>
    internal Vector3 LastPosition { get; set; }

    internal void Restart(Vector3 position)
    {
        On = true;
        Accumulator = 0;
        Count = 0;
        NextInterval = float.NaN;
        LastPosition = position;
    }
}

/// <summary>An emitter's parameters p0–p11 in engine units for its shape codes (R-Units).</summary>
internal sealed class CompiledEmitter
{
    public CompiledEmitter(ParticleEmitter data, ParticleClass owner)
    {
        Data = data;
        Parameters = new ParticleInput[Par3.EmitterParameters];
        for (int i = 0; i < Parameters.Length; i++)
            Parameters[i] = owner.Input(i < data.Parameters.Count ? data.Parameters[i] : ParticleValue.None, UnitOf(data, i));
    }

    public ParticleEmitter Data { get; }
    public ParticleInput[] Parameters { get; }

    /// <summary>Rate p0–p1 (intervals in seconds, Distance in units), position p2–p4 (units), direction p5–p7 (degrees for angles), speed p8–p9 (u/s).</summary>
    private static ParticleUnit UnitOf(ParticleEmitter e, int slot) => slot switch
    {
        0 or 1 => e.Rate is EmitterRate.Continuous or EmitterRate.Random or EmitterRate.Attractor ? ParticleUnit.Time : ParticleUnit.None,
        5 => e.Direction is EmitterDirection.Cone or EmitterDirection.Ring or EmitterDirection.Inaccurate ? ParticleUnit.Angle : ParticleUnit.None,
        6 => e.Direction is EmitterDirection.Ring or EmitterDirection.Inaccurate ? ParticleUnit.Angle : ParticleUnit.None,
        8 or 9 => ParticleUnit.Speed,
        _ => ParticleUnit.None,
    };
}

/// <summary>
/// Emission (particles.md §5): rate-driven emitters each tick and action-driven ones (EmitParticles). A child starts in
/// the emitting particle's frame (local +Y forward): its position by the Position shape, its direction by the
/// Direction shape, its speed, its orientation by Orientation/OrientationUp, its link by LinkTo; it carries the damage
/// owner only when its class has HasDamageOwner (and the emitter has one), and the shooter's inaccuracy. Children
/// outlive their parent (R-Orphans).
/// </summary>
internal static class ParticleEmitters
{
    /// <summary>A runaway rate (a tiny interval) emits at most this many times per tick.</summary>
    private const int MaxPerTick = 64;

    /// <summary>The rate-driven emitters of a particle, after its lifetime (R-TickOrder).</summary>
    public static void Run(ParticleWorld w, Particle p)
    {
        for (int i = 0; i < p.Emitters.Count && p.Alive; i++)
        {
            var state = p.Emitters[i];
            if (!state.On) continue;
            int due = Due(w, p, p.Class.Emitters[i], state);
            for (int k = 0; k < due && state.On && p.Alive; k++) EmitOnce(w, p, i);
        }
    }

    /// <summary>EmitParticles: <paramref name="count"/> emissions now, on or off. Returns the particles created.</summary>
    public static int Emit(ParticleWorld w, Particle p, int emitter, int count)
    {
        if (emitter < 0 || emitter >= p.Emitters.Count) return 0;
        int created = 0;
        for (int k = 0; k < count && p.Alive; k++) created += EmitOnce(w, p, emitter);
        return created;
    }

    /// <summary>
    /// R-AnimEmit (ours): a damaging particle an animation attaches for a short frame range emits on its next tick. The
    /// thunderbolt's idle attaches w13_muro_e01 for 7 frames of every 10 at an interval of 7.5 ticks: counted from each
    /// start it would never fire, and the data has it fire.
    /// </summary>
    public static void PrimeContinuous(ParticleWorld w, Particle p)
    {
        for (int i = 0; i < p.Emitters.Count; i++)
            if (p.Class.Emitters[i] is { Data.Rate: EmitterRate.Continuous } e && p.Emitters[i].On)
                p.Emitters[i].Accumulator = e.Parameters[0].Read(p, w.Random);
    }

    /// <summary>How many emissions are due this tick (R-EmitAccum).</summary>
    private static int Due(ParticleWorld w, Particle p, CompiledEmitter e, EmitterState s)
    {
        var data = e.Data;
        switch (data.Rate)
        {
            case EmitterRate.Continuous:
            {
                float interval = e.Parameters[0].Read(p, w.Random);
                if (interval <= 0) return 1;   // Interval 0: one per tick
                s.Accumulator += 1;
                int n = (int)MathF.Floor(s.Accumulator / interval);
                s.Accumulator -= n * interval;
                return Math.Min(n, MaxPerTick);
            }
            case EmitterRate.Random:
            {
                s.Accumulator += 1;
                int n = 0;
                while (n < MaxPerTick)
                {
                    if (float.IsNaN(s.NextInterval)) s.NextInterval = Uniform(w, e.Parameters[0].Read(p, w.Random), e.Parameters[1].Read(p, w.Random));
                    if (s.Accumulator < s.NextInterval) break;
                    s.Accumulator -= MathF.Max(s.NextInterval, 0);
                    s.NextInterval = float.NaN;
                    n++;
                }
                return n;
            }
            case EmitterRate.Instant:
                // R-Instant: with a threshold all its emissions happen at once; without one, one emission per tick while on.
                return (data.Flags & EmitterFlags.TurnOffAtThreshold) != 0 ? MaxPerTick : 1;
            case EmitterRate.Distance:
            {
                s.Accumulator += Vector3.Distance(p.Position, s.LastPosition);
                s.LastPosition = p.Position;
                float distance = e.Parameters[0].Read(p, w.Random);
                if (distance <= 0) return 0;
                int n = (int)MathF.Floor(s.Accumulator / distance);
                s.Accumulator -= n * distance;
                return Math.Min(n, MaxPerTick);
            }
            default:
                return 0;   // Attractor rate: not reached by the weapons (particles.md §5.2)
        }
    }

    /// <summary>
    /// One emission: counts towards the threshold, then (by Probability) creates Copies children. OnePerAttractor: Copies
    /// children for every candidate of the emitting particle's attractor block (R-AttractSelect), each aimed at its own
    /// with the Attractor direction; with AtLeastOne and no candidate, one emission aimed straight.
    /// </summary>
    private static int EmitOnce(ParticleWorld w, Particle p, int index)
    {
        var e = p.Class.Emitters[index];
        var s = p.Emitters[index];
        var data = e.Data;
        s.Count++;
        if ((data.Flags & EmitterFlags.TurnOffAtThreshold) != 0 && s.Count >= data.TurnOffThreshold) s.On = false;
        if (data.Probability < 1 && w.Random.NextSingle() >= data.Probability) return 0;
        var cls = p.Class.EmitterClasses[index];
        if (cls is null) return 0;   // R-MissingClass: inert
        IReadOnlyList<Fighter?> targets = new Fighter?[] { null };
        if ((data.Flags & EmitterFlags.OnePerAttractor) != 0)
        {
            targets = ParticleAttractors.Candidates(w, p);
            if (targets.Count == 0 && (data.Flags & EmitterFlags.AtLeastOne) != 0) targets = new Fighter?[] { null };
        }
        else if (data.Direction == EmitterDirection.Attractor)
            targets = new[] { p.Attractor is { Alive: true } current ? current : ParticleAttractors.Best(w, p) };
        int copies = (int)MathF.Round(data.Copies), created = 0;
        foreach (var target in targets)
            for (int copy = 0; copy < copies; copy++)
                if (Child(w, p, e, s, cls, copy, copies, target) is not null) created++;
        return created;
    }

    private static Particle? Child(ParticleWorld w, Particle p, CompiledEmitter e, EmitterState s, ParticleClass cls, int copy, int copies,
        Fighter? target)
    {
        var data = e.Data;
        var prm = e.Parameters;
        float Read(int i) => prm[i].Read(p, w.Random);

        var localPosition = data.Position switch
        {
            EmitterPosition.Line => new Vector3(0, Uniform(w, -Read(2), Read(2)), 0),
            EmitterPosition.Circle => Circle(w, Uniform(w, Read(2), Read(3))),
            EmitterPosition.Sphere => RandomUnit(w) * Uniform(w, Read(2), Read(3)),
            EmitterPosition.Offset => new Vector3(Read(2), Read(3), Read(4)),
            _ => Vector3.Zero,
        };
        var localDirection = data.Direction switch
        {
            EmitterDirection.Random => RandomUnit(w),
            EmitterDirection.Cone => Cone(w, Read(5)),
            EmitterDirection.Ring => Ring(Read(5), Read(6) + 2 * MathF.PI * copy / Math.Max(copies, 1)),
            EmitterDirection.Offset => new Vector3(Read(5), Read(6), Read(7)) is var d && d.LengthSquared() > 1e-12f
                ? Vector3.Normalize(d) : Vector3.UnitY,
            EmitterDirection.Inaccurate => Cone(w, Read(5) + Read(6) * p.Inaccuracy),
            _ => Vector3.UnitY,   // Straight, and Attractor without an attractor
        };
        float speed = Read(8);
        if (data.Speed == EmitterSpeed.Stratified && copies > 1) speed += (Read(9) - speed) * copy / (copies - 1);

        var q = p.Orientation;
        var position = p.Position + Vector3.Transform(localPosition, q);
        var direction = Vector3.Transform(localDirection, q);
        if (data.Direction == EmitterDirection.Attractor && target is not null
            && ParticleAttractors.AimPoint(target) - position is var toward && toward.LengthSquared() > 1e-10f)
            direction = Vector3.Normalize(toward);
        var velocity = direction * speed;
        if ((data.Flags & EmitterFlags.EmitWithParentVelocity) != 0) velocity += p.Velocity;

        var forward = (data.Flags & EmitterFlags.OrientToVelocity) != 0 && velocity.LengthSquared() > 1e-12f
            ? velocity
            : Axis(data.Orientation, p, position, direction, velocity);
        var up = Axis(data.OrientationUp, p, position, direction, velocity);
        var link = data.LinkTo.Kind switch
        {
            EmitterLinkKind.This => p,
            EmitterLinkKind.Link => p.Link,
            EmitterLinkKind.Emitter when data.LinkTo.Emitter < p.Emitters.Count => p.Emitters[data.LinkTo.Emitter].LastEmitted,
            _ => null,
        };
        var gone = link is { Alive: false } ? link : null;
        if (gone is not null) link = null;
        var child = w.Create(cls, position, ParticleMath.Frame(forward, up), velocity, cls.HasDamageOwner ? p.Owner : null,
            link, slot: false, parent: p, towards: target,
            tint: (data.Flags & EmitterFlags.InheritTint) != 0 ? p.Class.Tint.PeekColor(p) : null);
        if (child is not null)
        {
            s.LastEmitted = child;
            child.BrokenLink = gone;   // R-BeamHold
        }
        return child;
    }

    /// <summary>An Orientation/OrientationUp code as a world direction (emitter-relative codes fall back to the emission direction).</summary>
    private static Vector3 Axis(EmitterOrientation code, Particle p, Vector3 position, Vector3 direction, Vector3 velocity)
    {
        var q = p.Orientation;
        var moving = velocity.LengthSquared() > 1e-12f ? Vector3.Normalize(velocity) : direction;
        var fromEmitter = position - p.Position;
        var away = fromEmitter.LengthSquared() > 1e-12f ? Vector3.Normalize(fromEmitter) : direction;
        return code switch
        {
            EmitterOrientation.LocalPosX => Vector3.Transform(Vector3.UnitX, q),
            EmitterOrientation.LocalNegX => -Vector3.Transform(Vector3.UnitX, q),
            EmitterOrientation.LocalPosY => Vector3.Transform(Vector3.UnitY, q),
            EmitterOrientation.LocalNegY => -Vector3.Transform(Vector3.UnitY, q),
            EmitterOrientation.LocalPosZ => Vector3.Transform(Vector3.UnitZ, q),
            EmitterOrientation.LocalNegZ => -Vector3.Transform(Vector3.UnitZ, q),
            EmitterOrientation.WorldPosX => Vector3.UnitX,
            EmitterOrientation.WorldNegX => -Vector3.UnitX,
            EmitterOrientation.WorldPosY => Vector3.UnitY,
            EmitterOrientation.WorldNegY => -Vector3.UnitY,
            EmitterOrientation.WorldPosZ => Vector3.UnitZ,
            EmitterOrientation.WorldNegZ => -Vector3.UnitZ,
            EmitterOrientation.Velocity => moving,
            EmitterOrientation.ReverseVelocity => -moving,
            EmitterOrientation.TowardsEmitter => -away,
            EmitterOrientation.AwayFromEmitter => away,
            _ => Vector3.Transform(Vector3.UnitY, q),
        };
    }

    private static float Uniform(ParticleWorld w, float min, float max) => min + (max - min) * w.Random.NextSingle();

    /// <summary>A point at <paramref name="radius"/> in the local XZ plane, at a random angle.</summary>
    private static Vector3 Circle(ParticleWorld w, float radius)
    {
        float a = 2 * MathF.PI * w.Random.NextSingle();
        return new Vector3(MathF.Cos(a) * radius, 0, MathF.Sin(a) * radius);
    }

    /// <summary>A uniformly random unit vector.</summary>
    private static Vector3 RandomUnit(ParticleWorld w)
    {
        float y = 2 * w.Random.NextSingle() - 1, a = 2 * MathF.PI * w.Random.NextSingle(), r = MathF.Sqrt(MathF.Max(0, 1 - y * y));
        return new Vector3(r * MathF.Cos(a), y, r * MathF.Sin(a));
    }

    /// <summary>R-Cone: uniform over the cap within <paramref name="halfAngle"/> of local +Y (CenterBias ignored).</summary>
    private static Vector3 Cone(ParticleWorld w, float halfAngle)
    {
        float cos = 1 - w.Random.NextSingle() * (1 - MathF.Cos(MathF.Min(MathF.Abs(halfAngle), MathF.PI)));
        return Ring(MathF.Acos(Math.Clamp(cos, -1, 1)), 2 * MathF.PI * w.Random.NextSingle());
    }

    /// <summary>The direction <paramref name="angle"/> off local +Y at <paramref name="around"/> about it (from local +X toward +Z).</summary>
    private static Vector3 Ring(float angle, float around) =>
        new(MathF.Sin(angle) * MathF.Cos(around), MathF.Cos(angle), MathF.Sin(angle) * MathF.Sin(around));
}
