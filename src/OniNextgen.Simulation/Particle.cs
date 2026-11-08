using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// One live particle (docs/formats/particles.md §2): its class, where it is and where it was at the start of the tick,
/// its velocity (units per tick) and orientation (local +Y forward, +Z up), age and remaining lifetime in ticks, its
/// variables, its damage owner and its link. Created and changed only by its <see cref="ParticleWorld"/>.
/// </summary>
public sealed partial class Particle
{
    internal Particle(int id, ParticleClass particleClass, Vector3 position, Quaternion orientation, Vector3 velocity,
        Fighter? owner, Particle? link, bool slot)
    {
        Id = id;
        Class = particleClass;
        Position = PreviousPosition = position;
        Orientation = orientation;
        Velocity = velocity;
        Owner = owner;
        Link = link;
        IsSlot = slot;
        int variables = particleClass.Data.Variables.Count;
        Floats = new float[variables];
        Colors = new uint[variables];
        int actions = particleClass.Actions.Length;
        Off = new bool[actions];
        // The class's initially switched-off Update actions [L]: the original's mask is one 32-bit word, so actions
        // past 31 always start on; Off is consulted only for the Update list, so bits on other events' actions are
        // inert.
        uint mask = particleClass.Data.ActionMask;
        for (int i = 0; i < Math.Min(actions, 32); i++) Off[i] = (mask >> i & 1) != 0;
        EnableBelow = new float[actions];
        DisableBelow = new float[actions];
        Array.Fill(EnableBelow, float.NaN);
        Array.Fill(DisableBelow, float.NaN);
        Emitters = particleClass.Data.Emitters
            .Select(e => new EmitterState { On = (e.Flags & EmitterFlags.InitiallyOn) != 0, LastPosition = position })
            .ToArray();
    }

    public int Id { get; }

    /// <summary>A particle the level placed (PART, ENVP, an object's particle; R-ChargeGlass), not a weapon's or an effect's.</summary>
    public bool Placed { get; internal set; }
    public ParticleClass Class { get; }
    public Vector3 Position { get; internal set; }

    /// <summary>The position at the start of the last tick's step (the sweep's start).</summary>
    public Vector3 PreviousPosition { get; internal set; }

    /// <summary>Units per tick.</summary>
    public Vector3 Velocity { get; internal set; }

    /// <summary>
    /// MoveSpiral's and RandomSwirl's sideways offset this tick (R-Spiral): added to <see cref="Position"/> where the
    /// particle is drawn and where it collides; the line of flight itself stays straight.
    /// </summary>
    public Vector3 Offset { get; internal set; }

    /// <summary>R-BeamHold: the world tick the particle died (only meaningful once it is not <see cref="Alive"/>).</summary>
    public long DiedTick { get; internal set; }

    /// <summary>R-BeamHold: the link this particle lost, whose last place its ribbon still reaches for a moment.</summary>
    public Particle? BrokenLink { get; internal set; }

    /// <summary>The ambient sound the particle plays (AmbientSound; null: none); it stops with EndAmbientSound or the particle.</summary>
    public string? Ambient { get; internal set; }

    /// <summary>At rest for good (StopIfSlow, StickToWall): MoveLine, gravity, drag and SetVelocity no longer move it.</summary>
    public bool Stopped { get; internal set; }

    /// <summary>The particle's frame: local +Y is its forward, +Z its up.</summary>
    public Quaternion Orientation { get; internal set; }

    /// <summary>Ticks stepped since creation.</summary>
    public int Age { get; internal set; }

    /// <summary>Ticks until the Lifetime event; +∞ when immortal.</summary>
    public float LifeLeft { get; internal set; }

    public bool Alive { get; internal set; } = true;

    /// <summary>Not drawn and never hits characters; it still moves, collides with walls and emits (Show/Hide).</summary>
    public bool Hidden { get; internal set; }

    /// <summary>The damage owner: the fighter its damage is attributed to (null when it has none or the owner left).</summary>
    public Fighter? Owner { get; internal set; }

    /// <summary>
    /// The character whose weapon the particle comes from, passed to every child and effect whatever its HasDamageOwner
    /// (w11_ba1_p01, w12_ba2_p01 and the w9_scr puffs have none): R-OwnerSkip and SelfImmune spare this one. Null when it
    /// left the world.
    /// </summary>
    public Fighter? Shooter { get; internal set; }

    /// <summary>The particle this one is linked to (particles.md §5.3); null when none or after the link died.</summary>
    public Particle? Link { get; internal set; }

    /// <summary>A decal an impact left (R-ImpactDecal), counted against its class's MaxDecals; fades instead of dying.</summary>
    public bool IsImpactDecal { get; internal set; }

    /// <summary>The switchable piece an impact decal lies on (a door): it goes when the piece is hidden. Null: the static level.</summary>
    public PieceKey? DecalPiece { get; internal set; }

    /// <summary>SetTextureTick's value: the texture clock's reading at <see cref="TextureTickAge"/> (R-TextureFrame).</summary>
    public float TextureTick { get; internal set; }

    /// <summary>The <see cref="Age"/> when SetTextureTick last ran.</summary>
    public int TextureTickAge { get; internal set; }

    /// <summary>What the lens-flare test has seen (R-Flare), kept by <see cref="Presentation.LensFlares"/>: 0 hidden .. 1 fully seen.</summary>
    public float FlareVisibility { get; set; }

    /// <summary>The flare test has run for this particle (R-Flare): a new one starts seen or hidden, without a fade in.</summary>
    public bool FlareTested { get; set; }

    /// <summary>The frame of <see cref="Presentation.LensFlares"/> from which this flare wants its next test.</summary>
    public int FlareNextTest { get; set; }

    /// <summary>The last flare test found the way clear.</summary>
    public bool FlareSeen { get; set; }

    /// <summary>A weapon's persistent slot particle: never dropped by the cap.</summary>
    public bool IsSlot { get; }

    /// <summary>One state per emitter of the class.</summary>
    public IReadOnlyList<EmitterState> Emitters { get; }

    /// <summary>R-Prime (SuperBallTrigger): the next wall or character hit raises Explode instead of HitWall/HitCharacter.</summary>
    public bool Primed { get; internal set; }

    /// <summary>The shooter's multiplier for Inaccurate emitter directions (1 for the player), passed to every child.</summary>
    public float Inaccuracy { get; internal set; } = 1;

    /// <summary>The particle that emitted this one (null for slots, impact effects of no particle, and test particles).</summary>
    public Particle? Parent { get; internal set; }

    /// <summary>
    /// The character it is attracted to (homing, springs, Attractor emitters): chosen by the class's attractor block when
    /// it is made and again by FindAttractor (R-AttractSelect); null when none qualifies.
    /// </summary>
    public Fighter? Attractor { get; internal set; }

    /// <summary>Ticks until FindAttractor looks again (0: at its next run).</summary>
    public int AttractorCheckIn { get; internal set; }

    /// <summary>The hit of the last tick's step (wall or character), null when it hit nothing.</summary>
    public ParticleHit? LastHit { get; internal set; }

    /// <summary>
    /// Where the next sweep starts instead of the last position (consumed by it): a weapon's shot sweeps its first tick
    /// from the grip, so a muzzle through a wall hits the wall's near side (R-MuzzleSweep).
    /// </summary>
    public Vector3? StartSweepAt { get; internal set; }

    /// <summary>A weapon slot's grip point (R-MuzzleSweep): its children's first sweep starts there.</summary>
    internal Vector3? SweepOrigin { get; set; }

    /// <summary>The particle's local +Y in world space.</summary>
    public Vector3 Forward => Vector3.Transform(Vector3.UnitY, Orientation);

    /// <summary>The particle's local +Z in world space.</summary>
    public Vector3 Up => Vector3.Transform(Vector3.UnitZ, Orientation);

    /// <summary>A Float variable (0 when the class has none of that name).</summary>
    public float Float(string variable) => Class.VariableIndex(variable) is >= 0 and var i ? Floats[i] : 0;

    /// <summary>A Color variable, 0xAARRGGBB (0 when the class has none of that name).</summary>
    public uint Color(string variable) => Class.VariableIndex(variable) is >= 0 and var i ? Colors[i] : 0;

    /// <summary>RandomSwirl's sideways drift (R-Swirl).</summary>
    internal Vector3 Swirl { get; set; }

    /// <summary>The character an Attractor-direction emitter aimed it at (the EmittedTowards target).</summary>
    internal Fighter? EmittedTowards { get; set; }

    /// <summary>The characters this particle has hit (R-OncePerChar); null until the first.</summary>
    internal List<Fighter>? Struck { get; set; }

    internal float[] Floats { get; }
    internal uint[] Colors { get; }

    /// <summary>Update actions switched off by DisableNow (by index in the class's action array).</summary>
    internal bool[] Off { get; }

    /// <summary>EnableAtTime: the action is held off until the remaining lifetime is at most this (NaN: no gate).</summary>
    internal float[] EnableBelow { get; }

    /// <summary>DisableAtTime: the action runs until the remaining lifetime is at most this (NaN: no gate).</summary>
    internal float[] DisableBelow { get; }

    /// <summary>FadeOut is running: alpha falls to 0 over <see cref="FadeTicks"/> and the particle dies when its life runs out.</summary>
    internal bool Fading { get; set; }
    internal float FadeTicks { get; set; }

    /// <summary>Set when FadeOut or SetLifetime ran: the Lifetime list extended the life (R-LifetimeDie).</summary>
    internal bool LifeSet { get; set; }

    /// <summary>The class's lifetime was 0: a particle that returns to immortal after its Lifetime list.</summary>
    internal bool Immortal { get; set; }

    /// <summary>The Die list is running (a second Die inside it does nothing).</summary>
    internal bool Dying { get; set; }

    /// <summary>Whether Update action <paramref name="index"/> runs this tick (DisableNow, Enable/DisableAtTime).</summary>
    internal bool Runs(int index)
    {
        if (Off[index]) return false;
        if (!float.IsNaN(EnableBelow[index]) && LifeLeft > EnableBelow[index]) return false;
        if (!float.IsNaN(DisableBelow[index]) && LifeLeft <= DisableBelow[index]) return false;
        return true;
    }

    public override string ToString() => $"{Class.Name}#{Id}";
}

/// <summary>
/// What the renderer needs of a particle (particles.md §8), read without drawing random numbers: position (with the
/// spiral offset), frame, velocity, display type and texture or geometry, the appearance values (rotation in radians;
/// alpha includes FadeOut) and the link's position for contrails.
/// </summary>
public readonly record struct ParticleLook(Vector3 Position, Quaternion Orientation, Vector3 Velocity,
    ParticleDisplayType Display, string TexGeom, float Scale, float YScale, float Rotation, float Alpha, uint Tint,
    float XOffset, float XShorten, Vector3? LinkPosition);

/// <summary>Frame helpers for particles: local +Y is forward, +Z up, +X = Y × Z.</summary>
public static class ParticleMath
{
    /// <summary>
    /// The rotation whose local +Y points along <paramref name="forward"/> and whose +Z is as close to
    /// <paramref name="up"/> as possible (another axis when they are parallel).
    /// </summary>
    public static Quaternion Frame(Vector3 forward, Vector3 up)
    {
        var y = forward.LengthSquared() > 1e-12f ? Vector3.Normalize(forward) : Vector3.UnitY;
        var z = up - Vector3.Dot(up, y) * y;
        if (z.LengthSquared() < 1e-8f)
        {
            var other = MathF.Abs(y.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            z = other - Vector3.Dot(other, y) * y;
        }
        z = Vector3.Normalize(z);
        var x = Vector3.Cross(y, z);
        var m = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
    }
}
