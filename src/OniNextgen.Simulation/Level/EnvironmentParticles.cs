using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// One environment particle (level-objects.md §5.2): a PART object, an ONLV ENVP element or a particle of a created OBOA
/// object, with its tag, class and level-space matrix (an object's particles: their matrix in the object's frame times
/// the object's), its decal scale, whether it is created and the live particle (null when not created, its class is missing,
/// or it died).
/// </summary>
public sealed partial class EnvironmentParticle
{
    internal EnvironmentParticle(string tag, string className, Matrix4x4 transform, Vector2 decalScale, bool createdAtStart,
        SceneryInstance? owner = null, Matrix4x4? local = null)
    {
        Tag = tag;
        ClassName = className;
        Transform = transform;
        DecalScale = decalScale;
        CreatedAtStart = createdAtStart;
        Owner = owner;
        Local = local ?? Matrix4x4.Identity;
    }

    public string Tag { get; }
    public string ClassName { get; }
    public Matrix4x4 Transform { get; internal set; }

    /// <summary>
    /// The placement's decal size (PART 0x96, ENVP): a decal class's rectangle is 2·X by 2·Y units times its Scale
    /// (particles.md §13, R-Decal).
    /// </summary>
    public Vector2 DecalScale { get; }

    /// <summary>Created when the level starts (PART flag 0x2 clear; ENVP and object particles always).</summary>
    public bool CreatedAtStart { get; }

    /// <summary>The scenery object it belongs to (null for PART and ENVP particles).</summary>
    public SceneryInstance? Owner { get; }

    /// <summary>Its matrix in the owner's frame.</summary>
    public Matrix4x4 Local { get; }

    public bool Created { get; internal set; }
    public Particle? Live { get; internal set; }
}

/// <summary>
/// The level's environment particles (R-Particles): every PART object (flag 0x2: not created at the start) and ONLV ENVP
/// element is registered by tag and created when the world is built; a created OBOA object adds its particles and they
/// follow it. <c>particle tag command</c> reaches every particle with that tag: <c>create</c> (a live one is replaced),
/// <c>kill</c>, <c>reset</c> (killed, then created again if it was at the start), <c>do event</c> or just <c>event</c>
/// with the particle event names (<c>start</c>, <c>stop</c>, <c>pulse</c>, <c>explode</c>, …). Unknown tags do nothing
/// (the shipped scripts name a few); an unknown command or event warns once.
/// </summary>
public sealed partial class EnvironmentParticles : ILevelSystem
{
    /// <summary>The particle event names of the original's command, in <see cref="ParticleEvent"/> order.</summary>
    public static readonly IReadOnlyList<string> EventNames = new[]
    {
        "update", "pulse", "start", "stop", "bgfx_start", "bgfx_stop", "hit_wall", "hit_char", "lifetime", "explode",
        "brokenlink", "create", "die", "newattractor", "delay_start", "delay_stop",
    };

    private readonly LevelWorld _world;
    private readonly List<EnvironmentParticle> _all = new();

    public EnvironmentParticles(LevelWorld world)
    {
        _world = world;
        foreach (var p in world.Data.Objects.Records.Particles)
            _all.Add(new EnvironmentParticle(p.Tag, p.ClassName, LevelObjects.Transform(p.Position, p.Rotation), p.DecalScale, p.CreatedAtStart));
        foreach (var e in world.Data.Objects.EnvParticles)
            _all.Add(new EnvironmentParticle(e.Tag, e.ClassName, e.Transform, e.DecalScale, (e.Flags & ParticleObject.NotCreatedAtStart) == 0));
        foreach (var p in _all)
            if (p.CreatedAtStart) Create(p);
    }

    /// <summary>Every environment particle: PART objects, then ENVP elements, then created objects' particles.</summary>
    public IReadOnlyList<EnvironmentParticle> All => _all;

    /// <summary>Every particle class a level's environment can create (its library's environment roots), <c>glass_shard</c> included.</summary>
    public static IEnumerable<string> ClassNames(LevelObjects objects) =>
        objects.Records.Particles.Select(p => p.ClassName)
            .Concat(objects.EnvParticles.Select(e => e.ClassName))
            .Concat(objects.Scenery.SelectMany(o => o.Particles).Select(e => e.ClassName))
            .Append(Scenery.GlassShardClass)
            .Where(n => n.Length > 0).Distinct(StringComparer.Ordinal);

    /// <summary>
    /// Sends a <c>particle</c> command to every particle tagged <paramref name="tag"/>; returns how many it reached
    /// (null: the command or the event is unknown).
    /// </summary>
    public int? Send(string tag, string command, string? eventName)
    {
        ParticleEvent? e = null;
        if (command == "do") e = Event(eventName);
        else if (command is not ("create" or "kill" or "reset")) e = Event(command);
        if (command is not ("create" or "kill" or "reset") && e is null) return null;
        int reached = 0;
        foreach (var p in _all)
        {
            if (p.Tag != tag) continue;
            reached++;
            switch (command)
            {
                case "create":
                    Create(p);
                    break;
                case "kill":
                    Kill(p);
                    break;
                case "reset":
                    Kill(p);
                    if (p.CreatedAtStart) Create(p);
                    break;
                default:
                    if (p.Live is { Alive: true } live) _world.Combat.Particles.Send(live, e!.Value);
                    break;
            }
        }
        return reached;
    }

    public void Register(CommandRegistry commands) =>
        commands.Register("particle", "*", c =>
        {
            if (c.Args.Count < 2)
            {
                c.Warn("particle: syntax is particle <tag> <command> [event]");
                return CommandResult.Done();
            }
            if (Send(c.Str(0), c.Str(1), c.Has(2) ? c.Str(2) : null) is null)
                c.Warn($"particle: unknown command or event '{c.Str(1)}{(c.Has(2) ? " " + c.Str(2) : "")}'");
            return CommandResult.Done();
        });

    public void Step(LevelPhase phase) { }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_all.Count);
        foreach (var p in _all) hasher.Add(p.Live is { Alive: true } live ? live.Id : p.Created ? 0 : -1);
    }

    /// <summary>A created object's particles join (created now, at the object's matrix).</summary>
    internal void Add(SceneryInstance owner)
    {
        foreach (var e in owner.Object.Particles)
        {
            var p = new EnvironmentParticle(e.Tag, e.ClassName, e.Transform * owner.Transform, e.DecalScale, true, owner, e.Transform);
            _all.Add(p);
            Create(p);
        }
    }

    /// <summary>A killed object's particles die and leave the list.</summary>
    internal void Remove(SceneryInstance owner)
    {
        foreach (var p in _all.Where(p => p.Owner == owner).ToList())
        {
            Kill(p);
            _all.Remove(p);
        }
    }

    /// <summary>An animated object moved: its particles move with it.</summary>
    internal void Follow(SceneryInstance owner)
    {
        foreach (var p in _all)
        {
            if (p.Owner != owner) continue;
            p.Transform = p.Local * owner.Transform;
            if (p.Live is { Alive: true } live) _world.Combat.Particles.Place(live, p.Transform.Translation, Rotation(p.Transform));
        }
    }

    private static ParticleEvent? Event(string? name)
    {
        for (int i = 0; i < EventNames.Count; i++)
            if (EventNames[i] == name) return (ParticleEvent)i;
        return null;
    }

    private void Create(EnvironmentParticle p)
    {
        Kill(p);
        p.Created = true;
        var particles = _world.Combat.Particles;
        if (particles.Library.Find(p.ClassName) is not { } cls) return;
        p.Live = particles.Create(cls, p.Transform.Translation, Rotation(p.Transform), Vector3.Zero, owner: null);
        if (p.Live is { } live) live.Placed = true;
    }

    private void Kill(EnvironmentParticle p)
    {
        p.Created = false;
        if (p.Live is { } live) _world.Combat.Particles.Kill(live, raiseDie: false);
        p.Live = null;
    }

    /// <summary>The rotation part of a matrix (its rows normalised: OBOA matrices may carry a scale).</summary>
    private static Quaternion Rotation(Matrix4x4 m)
    {
        var x = Vector3.Normalize(new Vector3(m.M11, m.M12, m.M13));
        var y = Vector3.Normalize(new Vector3(m.M21, m.M22, m.M23));
        var z = Vector3.Normalize(new Vector3(m.M31, m.M32, m.M33));
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }
}
