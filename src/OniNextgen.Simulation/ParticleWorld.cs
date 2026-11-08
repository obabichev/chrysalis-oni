using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What particles can damage besides characters (R-Glass, particles.md §3.4): the level's breakable glass. A level world
/// gives its <see cref="ParticleWorld"/> one (<see cref="ParticleWorld.Environment"/>); without one nothing breaks.
/// </summary>
public interface IEnvironmentDamage
{
    /// <summary>Whether the piece is breakable glass (StopIfBreakable's question; broken or not).</summary>
    bool IsBreakable(PieceKey piece);

    /// <summary>DamageEnvironment: a particle hit the piece at <paramref name="point"/> flying along <paramref name="direction"/>.</summary>
    void Damage(PieceKey piece, Vector3 point, Vector3 direction);

    /// <summary>
    /// A blast with environment damage: every breakable pane the sphere touches. Null <paramref name="push"/> (DamageBlast):
    /// the shards are pushed off the pane; GlassCharge gives its BlastVelocity (units per tick): 0 shatters as if shot,
    /// otherwise the shards are blown away from <paramref name="center"/> at that speed.
    /// </summary>
    void Blast(Vector3 center, float radius, float? push = null);

    /// <summary>Whether a switchable piece is drawn now (an impact decal on it goes when it is not, R-ImpactDecal).</summary>
    bool IsShown(PieceKey piece) => true;
}

/// <summary>
/// Every live particle of a combat world, stepped once per tick after the characters move (spec §3.2, R-WorldOrder).
/// A particle class runs as data: its variables, its event lists and their actions (<see cref="ParticleActions"/>).
/// Each tick every particle that existed at the start of the step runs, in creation order (R-TickOrder): the Update
/// list (after BrokenLink when its link died, and following the link with LockPositionToLink), the sweep against the
/// level and its hit events, the lifetime countdown and the Lifetime event, then its emitters. Particles created during the step run from the next tick. Random numbers come from one generator seeded by
/// <see cref="CombatSettings.ParticleSeed"/>, drawn in creation and action order (R-Draw), so a world replays exactly.
/// </summary>
public sealed partial class ParticleWorld
{
    /// <summary>Event lists may raise events (Explode, Stop, Die); deeper nesting than this is cut off with a warning.</summary>
    private const int MaxEventDepth = 16;

    /// <summary>Lifetimes converted from seconds are not exact (0.1 s = 6.0000001 ticks): this little left counts as none.</summary>
    private const float LifeEpsilon = 1e-3f;

    private readonly List<Particle> _particles = new(), _withAiRadius = new(), _impactDecals = new();
    private readonly List<string> _warnings;
    private int _live, _depth, _nextId = 1;
    private bool _stepping, _stopList;

    internal ParticleWorld(ParticleLibrary library, ICollisionWorld level, CombatSettings settings, IReadOnlyList<Fighter> fighters)
    {
        Library = library;
        Level = level;
        Settings = settings;
        Fighters = fighters;
        Random = new SimRandom(settings.ParticleSeed);
        _warnings = new List<string>(library.Warnings);
    }

    public ParticleLibrary Library { get; }

    /// <summary>Every particle in creation order (during a step also the ones killed in it).</summary>
    public IReadOnlyList<Particle> Particles => _particles;

    /// <summary>
    /// The live non-slot particles whose class has an AIDodgeRadius or AIAlertRadius, in creation order: what every AI
    /// asks about every tick (R-Dodge), among the far more numerous effects.
    /// </summary>
    public IReadOnlyList<Particle> WithAiRadius => _withAiRadius;

    /// <summary>The live decals impacts left, oldest first (R-ImpactDecal).</summary>
    public IReadOnlyList<Particle> ImpactDecals => _impactDecals;

    /// <summary>Creations refused by the particle cap (R-ParticleCap).</summary>
    public int Dropped { get; private set; }

    /// <summary>Particles created so far.</summary>
    public int Created { get; private set; }

    /// <summary>The library's warnings (missing classes), then anything the engine noticed while running.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    internal ICollisionWorld Level { get; }

    /// <summary>The level's breakable glass (R-Glass), null in a fight without a level world: nothing breaks.</summary>
    public IEnvironmentDamage? Environment { get; set; }

    /// <summary>Where the sound actions and impact sounds go (the level's sound state); null: they are silent.</summary>
    public ISoundSink? Sounds { get; set; }

    /// <summary>Where the impact effects' AI noises go (the level's AI-noise channel, R-Hearing); null: none are made.</summary>
    public IAiNoiseSink? Noise { get; set; }

    /// <summary>The combat world's fighters (the characters particles hit, R-PartCollide).</summary>
    internal IReadOnlyList<Fighter> Fighters { get; }
    internal CombatSettings Settings { get; }
    internal Random Random { get; }

    /// <summary>
    /// Creates a particle: its variables take their initial values (drawn now), its lifetime is drawn (0 = immortal),
    /// then its Create list runs. Beyond <see cref="CombatSettings.MaxParticles"/> live particles a creation is dropped
    /// and counted (R-ParticleCap) unless it is a weapon's slot particle; null when dropped or killed by its Create list.
    /// </summary>
    public Particle? Create(ParticleClass particleClass, Vector3 position, Quaternion orientation, Vector3 velocity,
        Fighter? owner, Particle? link = null, bool slot = false) =>
        Create(particleClass, position, orientation, velocity, owner, link, slot, parent: null);

    /// <summary>
    /// A creation by <paramref name="parent"/> (an emitter or an effect): the child knows it and inherits its inaccuracy
    /// before its Create list runs; <paramref name="towards"/> is the character an Attractor-direction emitter aimed it at;
    /// <paramref name="tint"/> goes into the colour variable of its Tint (the engine's tint of a UseSpecialTint class, a
    /// parent's over an InheritTint emitter), a Tint without a variable keeping its own colour.
    /// </summary>
    internal Particle? Create(ParticleClass particleClass, Vector3 position, Quaternion orientation, Vector3 velocity,
        Fighter? owner, Particle? link, bool slot, Particle? parent, Fighter? towards = null, uint? tint = null)
    {
        if (!slot && _live >= Settings.MaxParticles)
        {
            Dropped++;
            return null;
        }
        var p = new Particle(_nextId++, particleClass, position, orientation, velocity, owner, link, slot);
        Created++;
        _live++;
        _particles.Add(p);
        if (!slot && (p.Class.Data.AIDodgeRadius > 0 || p.Class.Data.AIAlertRadius > 0)) _withAiRadius.Add(p);
        p.Parent = parent;
        p.StartSweepAt = parent?.SweepOrigin;   // R-MuzzleSweep: a slot's shot sweeps its first tick from the grip
        p.Shooter = parent is not null ? parent.Shooter : owner;
        if (parent is not null) p.Inaccuracy = parent.Inaccuracy;
        InitialiseVariables(p);
        if (tint is { } colour) particleClass.Tint.WriteColor(p, colour);
        float life = particleClass.Lifetime.Read(p, Random);
        p.Immortal = life <= 0;
        p.LifeLeft = p.Immortal ? float.PositiveInfinity : life;
        p.Hidden = (particleClass.Data.Flags2 & ParticleFlags2.InitiallyHidden) != 0;
        p.EmittedTowards = towards;
        if (particleClass.Data.Attractor.Target != AttractorTarget.None) p.Attractor = ParticleAttractors.Best(this, p);
        Send(p, ParticleEvent.Create);
        return p.Alive ? p : null;
    }

    /// <summary>
    /// R-ImpactDecal: a decal an impact leaves. Once its class has MaxDecals (0: no limit) that are not fading, the oldest
    /// of them fades over the class's DecalFadeFrames; and at <see cref="CombatSettings.MaxImpactDecals"/> live impact
    /// decals of all classes the oldest goes at once (a fade of 6000 frames must not pile up under steady fire).
    /// </summary>
    internal Particle? CreateImpactDecal(ParticleClass cls, Vector3 position, Quaternion orientation, Particle? parent, PieceKey? piece)
    {
        int limit = cls.Data.MaxDecals, held = 0, alive = 0;
        Particle? oldest = null, oldestOfAll = null;
        foreach (var d in _impactDecals)
        {
            if (!d.Alive) continue;
            alive++;
            oldestOfAll ??= d;
            if (d.Class != cls || d.Fading) continue;
            oldest ??= d;
            held++;
        }
        if (limit > 0 && held >= limit && oldest is not null) FadeDecal(oldest);
        if (alive >= Math.Max(1, Settings.MaxImpactDecals) && oldestOfAll is not null) Kill(oldestOfAll, raiseDie: false);
        var decal = Create(cls, position, orientation, Vector3.Zero, null, null, slot: false, parent: parent);
        if (decal is null) return null;
        decal.IsImpactDecal = true;
        decal.DecalPiece = piece;
        _impactDecals.Add(decal);
        return decal;
    }

    private void FadeDecal(Particle decal)
    {
        int frames = decal.Class.Data.DecalFadeFrames;
        if (frames <= 0)
        {
            Kill(decal, raiseDie: false);
            return;
        }
        decal.Fading = true;
        decal.FadeTicks = frames;
        decal.LifeLeft = frames;
    }

    /// <summary>Runs the particle's list for <paramref name="e"/> (nothing when it has none or is dead).</summary>
    public void Send(Particle particle, ParticleEvent e)
    {
        if (!particle.Alive) return;
        var (first, end) = particle.Class.Range(e);
        if (first >= end) return;
        if (_depth >= MaxEventDepth)
        {
            _warnings.Add($"{particle}: events nested deeper than {MaxEventDepth} at {e}; cut off");
            return;
        }
        _depth++;
        bool outer = _stopList;
        _stopList = false;
        try
        {
            var actions = particle.Class.Actions;
            for (int i = first; i < end && particle.Alive && !_stopList; i++)
                if (e != ParticleEvent.Update || particle.Runs(i)) ParticleActions.Run(this, particle, actions[i]);
        }
        finally
        {
            _depth--;
            _stopList = outer;
        }
    }

    /// <summary>StopIfBreakable: the rest of the event list that is running is skipped (the particle flies on).</summary>
    internal void StopList() => _stopList = true;

    /// <summary>EmitParticles: <paramref name="count"/> emissions of emitter #<paramref name="emitter"/> now, whether it is on or not; the particles created.</summary>
    public int Emit(Particle parent, int emitter, int count) => ParticleEmitters.Emit(this, parent, emitter, count);

    /// <summary>Puts a particle (a weapon's slot) at a new place and frame; its velocity is unchanged.</summary>
    public void Place(Particle particle, Vector3 position, Quaternion orientation)
    {
        particle.Position = position;
        particle.Orientation = orientation;
    }

    /// <summary>Removes a particle; the Die list runs first when <paramref name="raiseDie"/> (the Die action, not Chop).</summary>
    public void Kill(Particle particle, bool raiseDie)
    {
        if (!particle.Alive || particle.Dying) return;
        if (raiseDie && particle.Class.HasEvent(ParticleEvent.Die))
        {
            particle.Dying = true;
            Send(particle, ParticleEvent.Die);
            particle.Dying = false;
            if (!particle.Alive) return;
        }
        StopAmbient(particle);
        particle.Alive = false;
        particle.DiedTick = Ticks;
        _live--;
        if (!_stepping)
        {
            _particles.Remove(particle);
            _withAiRadius.Remove(particle);
            _impactDecals.Remove(particle);
        }
    }

    /// <summary>The particle's ambient sound stops (EndAmbientSound, a new AmbientSound, its death).</summary>
    internal void StopAmbient(Particle particle)
    {
        if (particle.Ambient is not { } ambient) return;
        particle.Ambient = null;
        Sounds?.Cue(SoundCue.AmbientStop(ambient, SoundCue.ParticleSlotBase + particle.Id));
    }

    /// <summary>Ticks stepped: the clock animated textures run by when nothing times them from a birth. Drawing only, not in the state hash.</summary>
    public long Ticks { get; private set; }

    /// <summary>What to draw for a particle (no random draws: random appearance values show their mean).</summary>
    public ParticleLook Look(Particle p)
    {
        var c = p.Class;
        float scale = c.Scale.Peek(p);
        float yScale = (c.Data.Flags1 & ParticleFlags1.UseSeparateYScale) != 0 ? c.YScale.Peek(p) : scale;
        float alpha = c.Alpha.Peek(p);
        if (p.Fading && p.FadeTicks > 0) alpha *= Math.Clamp(p.LifeLeft / p.FadeTicks, 0, 1);
        var link = p.Link is { Alive: true } l ? l.Position + l.Offset : Held(p.Link ?? p.BrokenLink) ?? EmittedLink(p);
        return new ParticleLook(p.Position + p.Offset, p.Orientation, p.Velocity, c.Display, c.Data.TexGeom, scale, yScale,
            c.Rotation.Peek(p), alpha, c.Tint.PeekColor(p), c.XOffset.Peek(p), c.XShorten.Peek(p), link);
    }

    /// <summary>
    /// The frame of an animated texture this particle shows (particles.md R-TextureFrame): timed from its birth when its class
    /// keeps a texture start tick, else by the clock all particles share; its id picks a random start. Draws no random numbers
    /// and changes nothing, so drawing leaves the simulation alone.
    /// </summary>
    public int TextureFrame(Particle p, TextureAnimation animation)
    {
        long clock = (p.Class.Data.Flags1 & ParticleFlags1.HasTextureStartTick) != 0
            ? p.Age - p.TextureTickAge + (long)p.TextureTick
            : Ticks;
        return animation.Frame(clock, ((uint)p.Id * 2654435761u) >> 12);
    }

    /// <summary>
    /// R-ContrailEmitter (particles.md §5.3): a Contrail class flagged IsContrailEmitter draws its ribbon from itself to the
    /// particle its first emitter last emitted, while that emitter is on: the chain its children form then starts at it (the
    /// wave motion cannon's muzzle, the stream projector's).
    /// </summary>
    private Vector3? EmittedLink(Particle p)
    {
        var c = p.Class;
        if ((c.Data.Flags2 & ParticleFlags2.IsContrailEmitter) == 0 || c.Display is not (ParticleDisplayType.Contrail or ParticleDisplayType.OrientedContrail)
            || p.Emitters.Count == 0 || p.Emitters[0] is not { On: true, LastEmitted: { } last })
            return null;
        return last.Alive ? last.Position + last.Offset : Held(last);
    }

    /// <summary>
    /// R-BeamHold (ours; particles.md §5.3): a ribbon's far end that has just died, by a hit on a target or a wall, stays where it
    /// died for this many ticks: long enough for the wave motion cannon's next particle (2.4 ticks), so a beam
    /// on a near target does not go out between one's hit and the next's birth. Drawing only.
    /// </summary>
    public const int RibbonHoldTicks = 3;

    private Vector3? Held(Particle? end) =>
        end is { Alive: false } && Ticks - end.DiedTick <= RibbonHoldTicks ? end.Position + end.Offset : null;

    /// <summary>
    /// How an impact decal looks: half its rectangle's side (Scale) and its alpha, each fixed per decal inside the class's
    /// random range from its id (drawing never draws numbers; the fade included), and its tint.
    /// </summary>
    public (float HalfSize, float Alpha, uint Tint) DecalLook(Particle p)
    {
        uint hash = (uint)p.Id * 2654435761u;
        float a = (hash >> 16) / 65536f, b = (hash & 0xFFFF) / 65536f;
        float alpha = p.Class.Alpha.At(p, b);
        if (p.Fading && p.FadeTicks > 0) alpha *= Math.Clamp(p.LifeLeft / p.FadeTicks, 0, 1);
        return (p.Class.Scale.At(p, a), alpha, p.Class.Tint.PeekColor(p));
    }

    /// <summary>The fighter left the world: its particles keep flying with no damage owner, and nothing homes on it any more.</summary>
    public void ForgetOwner(Fighter fighter)
    {
        foreach (var p in _particles)
        {
            if (p.Owner == fighter) p.Owner = null;
            if (p.Shooter == fighter) p.Shooter = null;
            if (p.Attractor == fighter) p.Attractor = null;
            if (p.EmittedTowards == fighter) p.EmittedTowards = null;
        }
    }

    /// <summary>Removes every particle (no events).</summary>
    public void Clear()
    {
        foreach (var p in _particles) p.Alive = false;
        _particles.Clear();
        _withAiRadius.Clear();
        _impactDecals.Clear();
        _live = 0;
    }

    internal void InitialiseVariables(Particle p)
    {
        var variables = p.Class.Data.Variables;
        for (int i = 0; i < variables.Count; i++)
        {
            var initial = p.Class.VariableInitials[i];
            if (variables[i].Type == ParticleVariableType.Color) p.Colors[i] = initial.ReadColor(p, Random);
            else p.Floats[i] = initial.Read(p, Random);
        }
    }

    /// <summary>One tick of every particle that exists now (R-TickOrder), then the dead are removed.</summary>
    internal void Step()
    {
        Ticks++;
        _stepping = true;
        int count = _particles.Count;
        for (int i = 0; i < count; i++)
            if (_particles[i].Alive) StepParticle(_particles[i]);
        if (Environment is { } environment)
            foreach (var d in _impactDecals)
                if (d.DecalPiece is { } piece && d.Alive && !environment.IsShown(piece)) Kill(d, raiseDie: false);
        _stepping = false;
        _particles.RemoveAll(p => !p.Alive);
        _withAiRadius.RemoveAll(p => !p.Alive);
        _impactDecals.RemoveAll(p => !p.Alive);
    }

    private void StepParticle(Particle p)
    {
        p.Age++;
        if (p.Link is { Alive: false })
        {
            p.BrokenLink = p.Link;
            p.Link = null;
            Send(p, ParticleEvent.BrokenLink);
            if (!p.Alive) return;
        }
        if (p.Link is { } link && (p.Class.Data.Flags2 & ParticleFlags2.LockPositionToLink) != 0) p.Position = link.Position;
        var from = p.StartSweepAt ?? p.Position + p.Offset;
        p.StartSweepAt = null;
        p.LastHit = null;
        p.PreviousPosition = p.Position;
        p.Offset = Vector3.Zero;
        Send(p, ParticleEvent.Update);
        if (!p.Alive) return;
        ParticleCollision.Sweep(this, p, from);
        if (!p.Alive) return;
        CountDown(p);
        if (p.Alive) ParticleEmitters.Run(this, p);
    }

    /// <summary>
    /// R-LifetimeDie: one tick less to live; at 0 a fading particle dies, any other runs its Lifetime list and then dies
    /// unless the list gave it a new lifetime (FadeOut, SetLifetime) or its class is immortal (a weapon slot's timer,
    /// w12_ba2_e02: it becomes immortal again).
    /// </summary>
    private void CountDown(Particle p)
    {
        p.LifeLeft -= 1;
        if (p.LifeLeft > LifeEpsilon) return;
        if (p.Fading)
        {
            Kill(p, raiseDie: false);
            return;
        }
        if (p.IsImpactDecal)
        {
            FadeDecal(p);   // R-ImpactDecal: a decal with a lifetime (d__BULLETMBO's glow) fades when it ends
            return;
        }
        p.LifeSet = false;
        Send(p, ParticleEvent.Lifetime);
        if (!p.Alive || p.LifeSet && p.LifeLeft > 0) return;
        if (p.Immortal) p.LifeLeft = float.PositiveInfinity;
        else Kill(p, raiseDie: false);
    }
}
