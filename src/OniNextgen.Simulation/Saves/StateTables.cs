using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// One save's or load's identity tables (plan, "The ghost rule"): every fighter, item, particle and script character by
/// id, the living ones and the ghosts: someone a saved reference still names after they left the world. A ghost keeps its
/// id and the few fields the code reads from such a reference, and stays out of every list of the world.
/// <see cref="Rows"/> is written first in a file and read first, so everything exists before anything links to it.
/// </summary>
public sealed class StateTables(LevelWorld world)
{
    private const int BrainIdle = 0, BrainPlayer = 1, BrainScripted = 2;

    private readonly Dictionary<int, Fighter> _fighters = new();
    private readonly Dictionary<int, WorldItem> _items = new();
    private readonly Dictionary<int, Particle> _particles = new();
    private readonly Dictionary<int, ScriptCharacter> _characters = new();
    private readonly SortedDictionary<int, Fighter> _ghostFighters = new();
    private readonly SortedDictionary<int, WorldItem> _ghostItems = new();
    private readonly SortedDictionary<int, Particle> _ghostParticles = new();
    private readonly SortedDictionary<int, ScriptCharacter> _ghostCharacters = new();

    // The living, as sets: a particle world's references are noted thousands of times per snapshot.
    private readonly HashSet<Fighter> _liveFighters = new(world.Combat.Fighters);
    private readonly HashSet<WorldItem> _liveItems = new(world.Combat.Items);
    private readonly HashSet<Particle> _liveParticles = new(world.Combat.Particles.Particles);
    private readonly HashSet<ScriptCharacter> _liveCharacters = new(world.Characters.All);

    public LevelWorld World { get; } = world;

    // ---- What the writer and the hasher note on the way ----

    /// <summary>A reference to a fighter who is not in the fight: a ghost. Called by the writer and the hasher.</summary>
    internal void Note(Fighter fighter)
    {
        if (!_liveFighters.Contains(fighter)) _ghostFighters[fighter.Id] = fighter;
    }

    internal void Note(WorldItem item)
    {
        if (!_liveItems.Contains(item)) _ghostItems[item.Id] = item;
    }

    internal void Note(Particle particle)
    {
        if (!_liveParticles.Contains(particle)) _ghostParticles[particle.Id] = particle;
    }

    internal void Note(ScriptCharacter character)
    {
        if (!_liveCharacters.Contains(character)) _ghostCharacters[character.Index] = character;
    }

    /// <summary>The fighters gone from the world that rows were written for (saves-check's <c>removed-fighter</c> row).</summary>
    internal int GhostFighters => _ghostFighters.Count;

    /// <summary>The ghosts noted so far (the deep compare looks only at their ghost fields).</summary>
    public IEnumerable<object> Ghosts => _ghostFighters.Values.Cast<object>().Concat(_ghostItems.Values).Concat(_ghostParticles.Values);

    // ---- What the reader resolves ----

    public Fighter? FighterById(int id) => id == 0 ? null : _fighters.GetValueOrDefault(id) ?? throw new SnapshotException($"no fighter {id}");
    public WorldItem? ItemById(int id) => id == 0 ? null : _items.GetValueOrDefault(id) ?? throw new SnapshotException($"no item {id}");
    public Particle? ParticleById(int id) => id == 0 ? null : _particles.GetValueOrDefault(id) ?? throw new SnapshotException($"no particle {id}");
    public ScriptCharacter? CharacterByIndex(int index) => index < 0 ? null : _characters.GetValueOrDefault(index) ?? throw new SnapshotException($"no script character {index}");

    // ---- Static data by place ----

    /// <summary>The index of <paramref name="item"/> in a fixed list of the level (doors, consoles, …).</summary>
    public int PlaceOf<T>(IReadOnlyList<T> all, T item) where T : class
    {
        for (int i = 0; i < all.Count; i++)
            if (ReferenceEquals(all[i], item)) return i;
        throw new SnapshotException($"a {typeof(T).Name} that is not in the level's list");
    }

    public int AnimationPlace(MoveAnimation animation) => World.Data.AnimationTable.Place(animation);

    public MoveAnimation AnimationAt(int place) => World.Data.AnimationTable.At(place);

    // ---- The rows: one code path for all three visitors ----

    /// <summary>
    /// Every fighter, script character, item and particle, living and ghost: what is needed to allocate them. The writer
    /// calls this after every other section, when the ghosts are known; the reader first. The levels' scripts and data
    /// are checked first: a snapshot of other data is refused.
    /// </summary>
    internal void Rows(IStateVisitor v)
    {
        uint fingerprint = v.UInt(DataFingerprint());
        if (v.Loading && fingerprint != DataFingerprint()) throw new SnapshotVersionException("the level's data or scripts changed since this snapshot");
        var combat = World.Combat;
        if (!v.Loading) CloseGhosts();
        var live = combat.Fighters;
        int fighters = v.Count(live.Count);
        for (int i = 0; i < fighters; i++) FighterRow(v, v.Loading ? null : live[i], ghost: false);
        int ghosts = v.Count(_ghostFighters.Count);
        var ghostFighters = v.Loading ? null : _ghostFighters.Values.ToArray();
        for (int i = 0; i < ghosts; i++) FighterRow(v, ghostFighters?[i], ghost: true);
        var characters = World.Characters.All;
        int count = v.Count(characters.Count);
        for (int i = 0; i < count; i++)
        {
            var row = CharacterRow(v, v.Loading ? null : characters[i]);
            if (v.Loading) World.Characters.AdoptRow(row!);
        }
        count = v.Count(_ghostCharacters.Count);
        var ghostCharacters = v.Loading ? null : _ghostCharacters.Values.ToArray();
        for (int i = 0; i < count; i++) CharacterRow(v, ghostCharacters?[i]);
        count = v.Count(combat.Items.Count);
        for (int i = 0; i < count; i++) ItemRow(v, v.Loading ? null : combat.Items[i], ghost: false);
        count = v.Count(_ghostItems.Count);
        var ghostItems = v.Loading ? null : _ghostItems.Values.ToArray();
        for (int i = 0; i < count; i++) ItemRow(v, ghostItems?[i], ghost: true);
        // The constructors already made the level's environment particles (EnvironmentParticles); the rows are the whole world's, so those go first.
        if (v.Loading) combat.Particles.Clear();
        var particles = combat.Particles.Particles;
        count = v.Count(particles.Count);
        for (int i = 0; i < count; i++) ParticleRow(v, v.Loading ? null : particles[i], ghost: false);
        count = v.Count(_ghostParticles.Count);
        var ghostParticles = v.Loading ? null : _ghostParticles.Values.ToArray();
        for (int i = 0; i < count; i++) ParticleRow(v, ghostParticles?[i], ghost: true);
    }

    /// <summary>A ghost's own references may name further ghosts.</summary>
    private void CloseGhosts()
    {
        foreach (var p in _ghostParticles.Values.ToArray())
            if (p.Attractor is { } a) Note(a);
        foreach (var c in _ghostCharacters.Values.ToArray()) Note(c.Fighter);
        foreach (var c in World.Characters.All) Note(c.Fighter);
    }

    /// <summary>What must match for a cursor or an animation number to mean the same: the scripts' sizes and the animations' names.</summary>
    private uint DataFingerprint()
    {
        uint h = 2166136261;
        void Add(string s)
        {
            foreach (char c in s) h = (h ^ c) * 16777619;
        }
        foreach (var a in World.Data.AnimationTable.All) Add(a.Name);
        Add(World.Doors.All.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(World.Consoles.All.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(World.Data.Placements.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(World.Data.Characters.LegacySetups.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (World.Data.Scripts is { } load)
            foreach (var file in load.Files)
            {
                Add(file.Path);
                Add(file.TokenCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        return h;
    }

    private void FighterRow(IStateVisitor v, Fighter? f, bool ghost)
    {
        int id = v.Int(f?.Id ?? 0);
        string key = v.Str(f is null ? null : SetupKey(f.Setup)) ?? "";
        bool flip = v.Bool(f?.Setup.Settings.FlipLift ?? false);
        int seed = v.Int(f?.Controller.Settings.Seed ?? 0);
        int maxHealth = v.Int(f?.MaxHealth ?? 0);
        int brain = v.Int(f is null ? 0 : BrainKind(f, ghost));
        int team = 0, health = 0;
        Vector3 position = default;
        float facing = 0;
        if (ghost)
        {
            team = v.Int(f?.Team ?? 0);
            health = v.Int(f?.Health ?? 0);
            position = v.Vec3(f?.Position ?? default);
            facing = v.Float(f?.Facing ?? 0);
            if (v.Loading && (!float.IsFinite(facing) || MathF.Abs(facing) > 100 || !float.IsFinite(position.X + position.Y + position.Z)))
                throw new SnapshotException($"fighter {id} has a position or facing that is not a place and an angle");
        }
        if (!v.Loading) return;
        var setup = World.Data.Setups.GetValueOrDefault(key) ?? throw new SnapshotException($"no fighter setup '{key}'");
        if (flip) setup = setup with { Settings = setup.Settings with { FlipLift = true } };
        var made = World.Combat.Allocate(id, setup, seed, maxHealth, inWorld: !ghost, position, facing);
        _fighters[id] = made;
        _pendingBrains[made] = brain;
        if (ghost) made.Ghost(team, health);
    }

    private readonly Dictionary<Fighter, int> _pendingBrains = new();

    /// <summary>After the characters exist: each fighter's brain is made as the level would make it, then its State overwrites it.</summary>
    internal void MakeBrains()
    {
        foreach (var (fighter, kind) in _pendingBrains.OrderBy(e => e.Key.Id))
            fighter.Brain = kind switch
            {
                BrainPlayer => World.PlayerBrain,
                BrainScripted => World.Characters.BrainFactory(World.Characters.Of(fighter) ?? throw new SnapshotException($"fighter {fighter.Id} has a scripted brain and no character")),
                _ => IdleBrain.Instance,
            };
    }

    private static int BrainKind(Fighter f, bool ghost) => f.Brain switch
    {
        _ when ghost => BrainIdle,
        PlayerBrain => BrainPlayer,
        ScriptedBrain => BrainScripted,
        IdleBrain => BrainIdle,
        var other => throw new SnapshotException($"{f.Name} #{f.Id} has a {other.GetType().Name}: only story characters can be saved"),
    };

    private string SetupKey(FighterSetup setup)
    {
        foreach (var (key, s) in World.Data.Setups.OrderBy(e => e.Key, StringComparer.Ordinal))
            if (ReferenceEquals(s.Moves, setup.Moves) && s.Name == setup.Name && ReferenceEquals(s.Ai, setup.Ai)) return key;   // a costume shares its moves and name with its class, not its AI block
        throw new SnapshotException($"the setup {setup.Name} is not in the level's data");
    }

    private ScriptCharacter? CharacterRow(IStateVisitor v, ScriptCharacter? c)
    {
        int index = v.Int(c?.Index ?? 0);
        string name = v.Str(c?.Name) ?? "";
        int fighter = v.Fighter(c?.Fighter)?.Id ?? 0;
        var placements = World.Data.Placements;
        int placement = v.Int(c?.Placement is { } p ? v.Tables.PlaceOf(placements, p) : -1);
        int? scriptId = v.OptInt(c?.ScriptId);
        bool legacy = v.Bool(c?.Setup is not null);
        if (!v.Loading) return null;
        bool placed = StateVisit.InRange(placement, placements.Count, "placement");
        LegacySetup? setup = null;
        if (legacy && !(scriptId is { } sid && World.Data.Characters.LegacySetups.TryGetValue(sid, out setup)))
            throw new SnapshotException($"no legacy setup {scriptId}");
        return _characters[index] = new ScriptCharacter(FighterById(fighter)!, name, index, placed ? placements[placement] : null, setup, scriptId);
    }

    private void ItemRow(IStateVisitor v, WorldItem? item, bool ghost)
    {
        int id = v.Int(item?.Id ?? 0);
        var powerUp = v.OptEnum(item?.PowerUp);
        var weapon = ghost ? null : v.Ref(item?.Weapon, static (s, w) => Weapon.Allocate(s, w));
        if (ghost)
        {
            var at = v.Vec3(item?.Position ?? default);
            if (v.Loading) _items[id] = WorldItem.Ghost(id, powerUp, at);
        }
        else if (v.Loading) _items[id] = World.Combat.AllocateItem(id, weapon, powerUp);
    }

    private void ParticleRow(IStateVisitor v, Particle? p, bool ghost)
    {
        int id = v.Int(p?.Id ?? 0);
        var cls = v.ParticleClass(p?.Class);
        // A ghost keeps only what the code reads through a reference to the dead (the ghost rule); IsSlot is for the cap on the living.
        bool slot = !ghost && v.Bool(p?.IsSlot ?? false);
        if (ghost)
        {
            var at = v.Vec3(p?.Position ?? default);
            var offset = v.Vec3(p?.Offset ?? default);
            var attractor = v.Fighter(p?.Attractor);
            int died = v.Int((int)(p?.DiedTick ?? 0));
            if (v.Loading) _particles[id] = Simulation.Particle.Ghost(id, cls, at, offset, attractor, died);
        }
        else if (v.Loading) _particles[id] = World.Combat.Particles.Allocate(id, cls, slot);
    }
}

/// <summary>A snapshot from another format version or other data: not damaged, but it cannot load (spec §6.1).</summary>
public sealed class SnapshotVersionException(string message) : SnapshotException(message);

/// <summary>
/// Every animation of a level's data by place: its setups' moves and overlays by class name, then the scripts' animations by name.
/// Built once per <see cref="LevelData"/> (<see cref="LevelData.AnimationTable"/>), at the level's start, so no capture pays for it.
/// </summary>
public sealed class AnimationTable
{
    private readonly List<MoveAnimation> _animations = new();
    private readonly Dictionary<MoveAnimation, int> _place = new(ReferenceEqualityComparer.Instance);

    public AnimationTable(LevelData data)
    {
        foreach (var (_, setup) in data.Setups.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            foreach (var a in setup.Moves.Animations) Add(a);
            foreach (var a in setup.Moves.Overlays) Add(a);
        }
        foreach (var (_, a) in data.ScriptAnimations.OrderBy(e => e.Key, StringComparer.Ordinal)) Add(a);
    }

    private void Add(MoveAnimation a)
    {
        if (_place.TryAdd(a, _animations.Count)) _animations.Add(a);
    }

    /// <summary>In place order.</summary>
    public IReadOnlyList<MoveAnimation> All => _animations;

    public int Place(MoveAnimation animation) =>
        _place.TryGetValue(animation, out int at) ? at : throw new SnapshotException($"the animation {animation.Name} is not in the level's data");

    public MoveAnimation At(int place) => place >= 0 && place < _animations.Count ? _animations[place] : throw new SnapshotException($"no animation {place}");
}
