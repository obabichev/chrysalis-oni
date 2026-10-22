using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic particle class records for the engine tests, in raw data units (seconds, units per second, degrees) like
/// the real classes. <see cref="New"/> starts a builder; the named classes are small versions of real ones.
/// </summary>
public static class ParticleClasses
{
    public static ParticleClassBuilder New(string name) => new(name);

    /// <summary>A library of every given class (each is a root), with optional impact tables.</summary>
    public static ParticleLibrary Library(ImpactData? impacts, params ParticleClassRecord[] records) =>
        ParticleLibrary.Load(records.ToDictionary(r => r.Name), records.Select(r => r.Name), impacts);

    public static ParticleLibrary Library(params ParticleClassRecord[] records) => Library(null, records);

    /// <summary>A combat world without fighters running these classes (on a flat floor unless a level is given).</summary>
    public static CombatWorld World(ICollisionWorld? level, CombatSettings? settings, params ParticleClassRecord[] records) =>
        new(level ?? BoxCollisionWorld.Flat(), settings, Library(records));

    public static CombatWorld World(params ParticleClassRecord[] records) => World(null, null, records);

    /// <summary>Creates a particle of the named class at <paramref name="position"/>, its local +Y along <paramref name="forward"/>.</summary>
    public static Particle Spawn(this CombatWorld world, string name, Vector3 position = default, Vector3? velocity = null,
        Vector3? forward = null, Fighter? owner = null, bool slot = false)
    {
        var particles = world.Particles;
        var cls = particles.Library.Find(name) ?? throw new ArgumentException($"no class {name}");
        var dir = forward ?? (velocity is { } v && v != Vector3.Zero ? Vector3.Normalize(v) : Vector3.UnitZ);
        return particles.Create(cls, position, ParticleMath.Frame(dir, Vector3.UnitY), velocity ?? Vector3.Zero, owner, slot: slot)
               ?? throw new InvalidOperationException("particle dropped");
    }

    public static CombatWorld Run(this CombatWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
        return world;
    }

    public static ParticleValue F(float value) => ParticleValue.Float(value);
    public static ParticleValue I(int value) => ParticleValue.Int(value);
    public static ParticleValue V(string variable) => ParticleValue.Variable(variable);
    public static ParticleValue N(string name) => ParticleValue.Instance(name);

    /// <summary>An emitter: rate, position, direction and speed codes with their parameters given by slot (p0–p11).</summary>
    public static ParticleEmitter Emitter(string className, EmitterRate rate = EmitterRate.Instant,
        EmitterDirection direction = EmitterDirection.Straight, float speed = 0, EmitterFlags flags = EmitterFlags.None,
        short threshold = 0, float probability = 1, float copies = 1, EmitterLink? link = null,
        EmitterPosition position = EmitterPosition.Point, EmitterSpeed speedKind = EmitterSpeed.Uniform,
        EmitterOrientation orientation = EmitterOrientation.LocalPosY,
        EmitterOrientation up = EmitterOrientation.LocalPosZ, params (int Slot, ParticleValue Value)[] parameters)
    {
        var p = new ParticleValue[Par3.EmitterParameters];
        p[8] = F(speed);
        foreach (var (slot, value) in parameters) p[slot] = value;
        return new ParticleEmitter(className, flags, threshold, probability, copies,
            link ?? new EmitterLink(EmitterLinkKind.None, -1), rate, position, direction, speedKind, orientation, up, p);
    }

    /// <summary>An immortal emitter shell: Pulse emits one particle of <paramref name="child"/> from emitter 0 (w1_tap_e01).</summary>
    public static ParticleClassRecord Shell(string name, string child, float speed = 900) => New(name)
        .Flags2(ParticleFlags2.Invisible)
        .Emit(Emitter(child, direction: EmitterDirection.Straight, speed: speed))
        .On(ParticleEvent.Pulse, ParticleActionType.EmitParticles, I(0), I(1))
        .Build();

    /// <summary>
    /// A w1_tap_p01-like bolt: 30 s life, MoveLine and the beam's shortening (1 → 0 at −22.5/s) in Update, Chop on
    /// HitWall, collides with walls and characters and carries the damage owner.
    /// </summary>
    public static ParticleClassRecord Bolt(string name = "bolt") => New(name)
        .Life(30)
        .Flags(ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner)
        .Var("shortening", F(1))
        .On(ParticleEvent.Update, ParticleActionType.MoveLine)
        .On(ParticleEvent.Update, ParticleActionType.AnimateToValue, new[] { "shortening" }, F(-22.5f), F(0))
        .On(ParticleEvent.HitWall, ParticleActionType.Chop)
        .Build();
}

/// <summary>Builds a <see cref="ParticleClassRecord"/>; actions are grouped by event in event order (Update first).</summary>
public sealed class ParticleClassBuilder
{
    private readonly string _name;
    private ParticleFlags1 _flags1;
    private ParticleFlags2 _flags2;
    private ParticleValue _lifetime = ParticleValue.Float(0), _radius = ParticleValue.Float(0);
    private uint _mask;
    private readonly List<ParticleVariable> _variables = new();
    private readonly List<(ParticleEvent Event, ParticleAction Action)> _actions = new();
    private readonly List<ParticleEmitter> _emitters = new();
    private ParticleAttractor _attractor = new(AttractorTarget.None, AttractorSelector.Distance, "",
        ParticleValue.Float(0), ParticleValue.Float(0), ParticleValue.Float(0), ParticleValue.Float(0), ParticleValue.Float(0));

    internal ParticleClassBuilder(string name) => _name = name;

    /// <summary>Lifetime in seconds (0 = immortal).</summary>
    public ParticleClassBuilder Life(float seconds) => Life(ParticleValue.Float(seconds));
    public ParticleClassBuilder Life(ParticleValue value) { _lifetime = value; return this; }
    public ParticleClassBuilder Radius(float units) { _radius = ParticleValue.Float(units); return this; }
    public ParticleClassBuilder Flags(ParticleFlags1 flags) { _flags1 |= flags; return this; }
    public ParticleClassBuilder Flags2(ParticleFlags2 flags) { _flags2 |= flags; return this; }
    public ParticleClassBuilder Attractor(ParticleAttractor attractor) { _attractor = attractor; return this; }
    public ParticleClassBuilder ActionMask(uint mask) { _mask = mask; return this; }

    public ParticleClassBuilder Var(string name, ParticleValue initial, ParticleVariableType type = ParticleVariableType.Float)
    {
        _variables.Add(new ParticleVariable(name, type, initial));
        return this;
    }

    public ParticleClassBuilder Emit(ParticleEmitter emitter)
    {
        _emitters.Add(emitter);
        return this;
    }

    public ParticleClassBuilder On(ParticleEvent e, ParticleActionType type, params ParticleValue[] inputs) =>
        On(e, type, Array.Empty<string>(), inputs);

    public ParticleClassBuilder On(ParticleEvent e, ParticleActionType type, string[] outputs, params ParticleValue[] inputs)
    {
        _actions.Add((e, new ParticleAction(type, outputs, inputs)));
        return this;
    }

    public ParticleClassRecord Build()
    {
        var ordered = _actions.Select((a, i) => (a, i)).OrderBy(x => x.a.Event).ThenBy(x => x.i).Select(x => x.a).ToList();
        var events = ordered.Select((a, i) => (a.Event, i)).GroupBy(x => x.Event)
            .Select(g => new ParticleEventRange(g.Key, g.First().i, g.Last().i + 1)).ToList();
        var none = ParticleValue.Float(0);
        return new ParticleClassRecord(_name, _flags1, _flags2, _lifetime, _radius, 0, 0, "",
            ParticleValue.Float(1), ParticleValue.Float(1), none, ParticleValue.Float(1), "tex", none, ParticleValue.Float(1),
            ParticleValue.Color(0xFFFFFFFF), none, none, none, none, 0, 0, 0, 0, none, _attractor,
            _variables, ordered.Select(a => a.Action).ToList(), events, _emitters) { ActionMask = _mask };
    }
}
