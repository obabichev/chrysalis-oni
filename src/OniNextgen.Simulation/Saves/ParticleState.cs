using System.Numerics;
using OniNextgen.Scripting;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

public sealed partial class CombatWorld
{
    partial void VisitParticles(IStateVisitor v)
    {
        Particles.VisitState(v);
        AnimationParticles.VisitState(v);
        DaodanParticles.VisitState(v);
    }
}

public sealed partial class ParticleWorld
{
    /// <summary>
    /// The particles themselves exist from the rows, in creation order. <see cref="Ticks"/> is a long and the visitor has no
    /// long: an int lasts over a year at 60 Hz. It is state: the host's animated textures run by it, and R-BeamHold compares
    /// <see cref="Particle.DiedTick"/> with it.
    /// </summary>
    internal void VisitState(IStateVisitor v)
    {
        foreach (var p in _particles) p.VisitState(v);
        v.List(_withAiRadius, static (s, p) => Need(s.Particle(p)));
        v.List(_impactDecals, static (s, p) => Need(s.Particle(p)));
        v.Rng(Random);
        _live = v.Int(_live);
        _depth = v.Int(_depth);
        _nextId = v.Int(_nextId);
        _stopList = v.Bool(_stopList);
        Dropped = v.Int(Dropped);
        Created = v.Int(Created);
        Ticks = v.Int((int)Ticks);
        if (v.Loading && (_live < 0 || _live > _particles.Count || _depth < 0 || _depth > MaxEventDepth || _nextId < 1 || Dropped < 0 || Created < 0 || Ticks < 0))
            throw new SnapshotException("the particle world's counters are out of range");
    }

    private static Particle Need(Particle? p) => p ?? throw new SnapshotException("a particle list names no particle");
}

public sealed partial class Particle
{
    internal void VisitState(IStateVisitor v)
    {
        Placed = v.Bool(Placed);
        Position = v.Vec3(Position);
        PreviousPosition = v.Vec3(PreviousPosition);
        Velocity = v.Vec3(Velocity);
        Offset = v.Vec3(Offset);
        DiedTick = v.Int((int)DiedTick);
        BrokenLink = v.Particle(BrokenLink);
        Ambient = v.Str(Ambient);
        Stopped = v.Bool(Stopped);
        Orientation = v.Quat(Orientation);
        Age = v.Int(Age);
        LifeLeft = v.Float(LifeLeft);
        Alive = v.Bool(Alive);
        Hidden = v.Bool(Hidden);
        Owner = v.Fighter(Owner);
        Shooter = v.Fighter(Shooter);
        Link = v.Particle(Link);
        IsImpactDecal = v.Bool(IsImpactDecal);
        DecalPiece = v.Opt(DecalPiece, static (s, k) => s.Piece(k));
        TextureTick = v.Float(TextureTick);
        TextureTickAge = v.Int(TextureTickAge);
        v.Floats(Floats);
        v.UInts(Colors);
        v.Bools(Off);
        v.Floats(EnableBelow);
        v.Floats(DisableBelow);
        foreach (var e in Emitters) e.VisitState(v);
        Primed = v.Bool(Primed);
        Inaccuracy = v.Float(Inaccuracy);
        Parent = v.Particle(Parent);
        Attractor = v.Fighter(Attractor);
        AttractorCheckIn = v.Int(AttractorCheckIn);
        LastHit = v.Opt(LastHit, StateCodecs.ParticleHit);
        StartSweepAt = v.OptVec3(StartSweepAt);
        SweepOrigin = v.OptVec3(SweepOrigin);
        Swirl = v.Vec3(Swirl);
        EmittedTowards = v.Fighter(EmittedTowards);
        if (v.Bool(Struck is not null))
        {
            Struck ??= new List<Fighter>();
            v.List(Struck, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("a struck list names no fighter"));
        }
        else Struck = null;
        Fading = v.Bool(Fading);
        FadeTicks = v.Float(FadeTicks);
        LifeSet = v.Bool(LifeSet);
        Immortal = v.Bool(Immortal);
        Dying = v.Bool(Dying);
    }
}

public sealed partial class EmitterState
{
    internal void VisitState(IStateVisitor v)
    {
        On = v.Bool(On);
        Accumulator = v.Float(Accumulator);
        Count = v.Int(Count);
        LastEmitted = v.Particle(LastEmitted);
        NextInterval = v.Float(NextInterval);
        LastPosition = v.Vec3(LastPosition);
    }
}

public static partial class StateCodecs
{
    public static ParticleHit ParticleHit(IStateVisitor v, ParticleHit h)
    {
        var point = v.Vec3(h.Point);
        var normal = v.Vec3(h.Normal);
        string material = v.Str(h.Material) ?? "";
        var victim = v.Fighter(h.Victim);
        int bone = v.Int(h.Bone);
        var piece = v.Opt(h.Piece, static (s, k) => s.Piece(k));
        return new ParticleHit(point, normal, material, victim, bone, piece);
    }
}

public sealed partial class AnimationParticles
{
    internal void VisitState(IStateVisitor v) =>
        v.Map(_tracks, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("a track for no fighter"), static (s, t) =>
        {
            t ??= new Track();
            t.VisitState(s);
            return t;
        }, StateOrder.Fighters);
}

public sealed partial class AnimationParticles
{
    private sealed partial class Track
    {
        internal void VisitState(IStateVisitor v)
        {
            Transitions = v.Int(Transitions);
            v.Map(Live, static (u, k) => u.Int(k), static (u, p) => u.Particle(p) ?? throw new SnapshotException("an attached particle that is none"), StateOrder.Ints);
            v.Set(Tried, static (u, k) => u.Int(k), StateOrder.Ints);
        }
    }
}

public sealed partial class DaodanParticles
{
    internal void VisitState(IStateVisitor v) =>
        v.Map(_live, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("an attached list for no fighter"), static (s, list) =>
        {
            list ??= new List<(int Bone, Particle Particle)>();
            s.List(list, static (u, e) =>
            {
                int bone = u.Int(e.Bone);
                if (u.Loading && (uint)bone >= (uint)Bones.Count) throw new SnapshotException($"an attached particle on the bone {bone}");   // BoneTransform indexes by it
                return (bone, u.Particle(e.Particle) ?? throw new SnapshotException("an attached particle that is none"));
            });
            return list;
        }, StateOrder.Fighters);
}
