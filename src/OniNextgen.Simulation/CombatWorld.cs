using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>Tunable constants of the combat rules, in Oni units and ticks. Rule names refer to docs/formats/combat.md and throws-and-inputs.md.</summary>
public sealed record CombatSettings
{
    /// <summary>Separation passes per tick for character collision (each pair is resolved in turn).</summary>
    public int SeparationPasses { get; init; } = 3;

    /// <summary>R-BlockAngle: a block holds against attackers within this many degrees of the facing (chr_block_angle as a half-angle).</summary>
    public float BlockAngle { get; init; } = 20f;

    // R-Buffer's input buffer stays ControllerSettings.InputBufferTicks (one source of truth; attacks read it from there).

    /// <summary>R-CrouchTiming: a press this soon after a crouch press from standing is served as standing with crouch held.</summary>
    public int CrouchTimingTicks { get; init; } = 4;

    /// <summary>R-ComboLink: blend length into a directly linked combo step.</summary>
    public int LinkBlend { get; init; } = 2;

    /// <summary>R-DirFirst: blend length when an attack replaces a first step or a walk step.</summary>
    public int DirFirstBlend { get; init; } = 6;

    /// <summary>R-Draw: the seed of the particle world's random numbers.</summary>
    public int ParticleSeed { get; init; } = 1;

    /// <summary>R-ParticleCap: live particles at most; further creations are dropped and counted (slot particles never).</summary>
    public int MaxParticles { get; init; } = 4096;

    /// <summary>
    /// At most this many impact decals of all classes live at once, fading ones included (R-ImpactDecal); below the data's
    /// 100 per class × 6 classes, and what the frame budget was measured with.
    /// </summary>
    public int MaxImpactDecals { get; init; } = 256;

    /// <summary>R-PartGravity: MoveGravity's g in units per tick² (Oni's character gravity); the action scales it by its Fraction.</summary>
    public float ParticleGravity { get; init; } = 0.06f;

    /// <summary>R-OwnerSkip: a particle does not collide with its shooter during its first this many ticks.</summary>
    public int OwnerSkipTicks { get; init; } = 3;

    /// <summary>
    /// R-FallDamage (movement.md §5.4): landings from high up hurt and kill. Off only for tests that stand a level's
    /// characters on one flat stand-in floor, where everyone placed above it would fall to it.
    /// </summary>
    public bool FallDamage { get; init; } = true;

    /// <summary>R-KDSum: the MinorKnockdown sum is multiplied by this every tick.</summary>
    public float KnockdownSumDecay { get; init; } = 0.95f;

    /// <summary>R-KDSum: from this sum a MinorKnockdown shot staggers…</summary>
    public float MinorKnockdownStagger { get; init; } = 2.2f;

    /// <summary>…and from this one it knocks down.</summary>
    public float MinorKnockdownFall { get; init; } = 4.1f;

    /// <summary>R-BlastLOS: a blast hurts only characters it can see (the data has no such test; off).</summary>
    public bool BlastLineOfSight { get; init; }

    /// <summary>
    /// R-Drop: dropped weapons never fade (wp_disable_fade). On by default, a remaster choice: in the original (false) a
    /// dropped weapon lies <see cref="Pickups.FreeTicks"/> and fades out over <see cref="Pickups.FadeTicks"/>.
    /// </summary>
    public bool DisableFade { get; init; } = true;
}

/// <summary>
/// Every character of a fight, stepped together at 60 Hz in a fixed order so the result is deterministic (spec §3.1):
/// brains think (all of them, on the previous tick's world), fighters prepare (attack input starts attacks, so every
/// fighter's new animation starts before anyone moves), controllers move them through the level, then characters are pushed apart (vertical cylinders), the fighters shoot (each weapon places its slot particles at the posed grip and fires), the particles step
/// (R-WorldOrder), attacks land (R-HitTest), the attack tokens follow the hits (<see cref="MeleeTokens"/>), and the items
/// lying in the world fall, rest and fade. A level world splits
/// the tick in two (<see cref="Think"/>, then its scripts, doors and trigger volumes, then <see cref="Act"/>; R-LevelOrder)
/// and reads the tick's <see cref="CharacterEvents"/> afterwards.
/// </summary>
public sealed partial class CombatWorld
{
    private readonly List<Fighter> _fighters = new();
    private readonly List<Fighter> _thinking = new();
    private readonly HitTest _hitTest = new();
    private readonly List<HitEvent> _hits = new();
    private readonly List<ShotEvent> _shots = new();
    private readonly List<WorldItem> _items = new();
    private readonly List<CharacterEvent> _events = new();
    private readonly List<ItemEvent> _itemEvents = new();
    // Events raised after Act (die scripts, the level's later phases, console lines between ticks, the next tick's
    // Timer phase): they belong to the next tick's list, so the next Think does not drop them.
    private readonly List<CharacterEvent> _late = new();
    private bool _acted = true;

    /// <summary>How many fighters <see cref="Remove"/> has taken out of this world (the save check's <c>removed-fighter</c> row, spec §8.7). Not in the hash.</summary>
    public int Removed { get; private set; }
    private readonly Dictionary<Fighter, CombatIntent> _intents = new();
    private int _nextId = 1, _nextItemId = 1;

    public CombatWorld(ICollisionWorld level, CombatSettings? settings = null, ParticleLibrary? particles = null)
    {
        Level = level;
        Settings = settings ?? new CombatSettings();
        DisableFade = Settings.DisableFade;
        Particles = new ParticleWorld(particles ?? ParticleLibrary.Empty, level, Settings, _fighters);
    }

    public ICollisionWorld Level { get; }

    /// <summary>The particles of this fight (shots, their effects, the weapons' slot particles).</summary>
    public ParticleWorld Particles { get; }

    /// <summary>Where the fight's sounds go (the particles' sound actions and impact sounds); null: silent.</summary>
    public ISoundSink? Sounds
    {
        get => Particles.Sounds;
        set => Particles.Sounds = value;
    }

    /// <summary>Where the fight's AI noises go (the particles' impact AI sounds; R-Hearing); null: the AIs hear nothing of it.</summary>
    public IAiNoiseSink? Noise
    {
        get => Particles.Noise;
        set => Particles.Noise = value;
    }
    public CombatSettings Settings { get; }
    public IReadOnlyList<Fighter> Fighters => _fighters;
    public int Tick { get; private set; }

    /// <summary>The hits of the last tick.</summary>
    public IReadOnlyList<HitEvent> Hits => _hits;

    /// <summary>The shots that hurt someone in the last tick (particle damage, in the order it was dealt).</summary>
    public IReadOnlyList<ShotEvent> Shots => _shots;

    /// <summary>The weapons and power-ups lying in the world, in creation order.</summary>
    public IReadOnlyList<WorldItem> Items => _items;

    /// <summary>The class particles the fighters' animations attach to bones (R-AnimParticles; stepped after the tick's hits).</summary>
    public AnimationParticles AnimationParticles { get; } = new();

    /// <summary>The particles Daodan mode attaches to the body (R-Daodan).</summary>
    public DaodanParticles DaodanParticles { get; } = new();

    /// <summary>The attack tokens of the fights hand to hand (ruling D8; stepped after the tick's hits).</summary>
    public MeleeTokens MeleeTokens { get; } = new();

    /// <summary>
    /// R-Drop: dropped weapons from now on never fade. Starts as <see cref="CombatSettings.DisableFade"/>; a level's
    /// <c>wp_disable_fade</c> changes it while the level runs.
    /// </summary>
    public bool DisableFade { get; set; }

    /// <summary>
    /// What happened to the characters this tick, in the order it happened (R-Hurt, R-Death): cleared when the tick's
    /// brains think, filled until its <see cref="Act"/> ends; what happens after that (a die script, a console line
    /// between ticks) opens the next tick's list.
    /// </summary>
    public IReadOnlyList<CharacterEvent> CharacterEvents => _events;

    /// <summary>
    /// Puts a weapon in the world at <paramref name="position"/> (it falls from there): placed weapons and NoFade ones
    /// never fade; dropped ones are gone after <see cref="Pickups.FreeTicks"/> + <see cref="Pickups.FadeTicks"/> when
    /// <see cref="DisableFade"/> is off (on by default: they stay).
    /// The weapon must be detached (no fighter holds it).
    /// </summary>
    public WorldItem AddItem(Weapon weapon, Vector3 position, bool placed = false)
    {
        bool fades = !placed && !DisableFade && (weapon.Class.Data.Flags & WeaponFlags.NoFade) == 0;
        var item = new WorldItem(_nextItemId++, weapon, null, position, fades ? Pickups.FreeTicks + Pickups.FadeTicks : float.PositiveInfinity);
        _items.Add(item);
        return item;
    }

    /// <summary>Puts a power-up in the world (placed: it never fades).</summary>
    public WorldItem AddItem(PowerUpKind kind, Vector3 position)
    {
        var item = new WorldItem(_nextItemId++, null, kind, position, float.PositiveInfinity);
        _items.Add(item);
        return item;
    }

    /// <summary>Takes an item out of the world (picked up).</summary>
    public void RemoveItem(WorldItem item)
    {
        item.Gone = true;
        _items.Remove(item);
    }

    /// <summary>
    /// Adds a fighter at <paramref name="position"/> facing <paramref name="facing"/> (radians), put on the floor below
    /// (within <paramref name="floorSearch"/> units) when there is one; null leaves placing to the caller (a level whose
    /// collision is not ready yet). Health defaults to the class's.
    /// </summary>
    public Fighter Spawn(FighterSetup setup, Vector3 position, float facing, IBrain brain, int team = 0, int? health = null,
        float? floorSearch = 50)
    {
        var settings = setup.Settings with { Seed = setup.Settings.Seed + _nextId * 7919 };
        var controller = new CharacterController(setup.Moves, position, facing, settings);
        if (floorSearch is { } below) controller.PlaceOnFloor(Level, below);
        var fighter = new Fighter(this, _nextId++, setup, controller, brain, team, health ?? setup.Stats.Health);
        _fighters.Add(fighter);
        return fighter;
    }

    /// <summary>Takes a fighter out of the fight; its weapon's slot particles go, particles it owns keep flying without an owner.</summary>
    public void Remove(Fighter fighter)
    {
        fighter.ReleaseWeapon();
        _fighters.Remove(fighter);
        Removed++;
        Particles.ForgetOwner(fighter);
        MeleeTokens.Leave(fighter);
    }

    /// <summary>
    /// R-AimPoint: where <paramref name="ray"/> first meets the level (shot geometry) or the bone spheres of a living
    /// fighter other than <paramref name="ignore"/>, else the point <paramref name="maxDistance"/> units along it; and
    /// the fighter it met, if any (the crosshair's Locked look). <paramref name="look"/>: the host asks (the crosshair, every frame): the
    /// fighters' spheres are posed for the question only, never kept (Task 12: a host's look must not change the world).
    /// </summary>
    public (Vector3 Point, Fighter? Character) Aim(AimRay ray, Fighter? ignore, float maxDistance = 5000, bool look = false)
    {
        var direction = ray.Direction.LengthSquared() > 1e-12f ? Vector3.Normalize(ray.Direction) : Vector3.UnitZ;
        var end = ray.Origin + direction * maxDistance;
        float best = Level.Cast(ray.Origin, end) is { } wall ? wall.Fraction : 1;
        Fighter? character = null;
        Span<Sphere> scratch = stackalloc Sphere[OniNextgen.Formats.Templates.Bones.Count];
        foreach (var f in _fighters)
        {
            if (f == ignore || !f.Alive || SweptSpheres.First(ray.Origin, end, 0, look ? f.LookSpheres(scratch) : f.HitSpheres()) is not { } hit) continue;
            if (hit.Fraction < best)
            {
                best = hit.Fraction;
                character = f;
            }
        }
        return (Vector3.Lerp(ray.Origin, end, best), character);
    }

    /// <summary>
    /// R-OurSight: <see cref="Aim"/> along a lobbed shot's arc: the firing mode's ProjectileSpeed (units a second) along
    /// <paramref name="ray"/>, its ProjectileGravity × the particles' gravity pulling it down each tick, as the AI's lead
    /// reckons it (GunAi). Where the shot first lands, walked in short chords; the end of its flight when it lands nowhere.
    /// </summary>
    public (Vector3 Point, Fighter? Character) AimArc(AimRay ray, float projectileSpeed, float projectileGravity, Fighter? ignore, bool look = false)
    {
        const int chordTicks = 5, chords = 60;
        var velocity = ray.Direction * projectileSpeed / 60;
        float pull = projectileGravity * Settings.ParticleGravity;
        var from = ray.Origin;
        for (int i = 1; i <= chords; i++)
        {
            float t = i * chordTicks;
            var to = ray.Origin + velocity * t - new Vector3(0, pull * t * t / 2, 0);
            var chord = to - from;
            float length = chord.Length();
            var hit = Aim(new AimRay(from, chord / length), ignore, length, look);
            if (hit.Character is not null || Vector3.DistanceSquared(hit.Point, to) > 1e-4f) return hit;
            from = to;
        }
        return (from, null);
    }

    /// <summary>Advances every fighter by one 60 Hz tick: <see cref="Think"/>, then <see cref="Act"/>.</summary>
    public void Step()
    {
        Think();
        Act();
    }

    /// <summary>
    /// The first half of a tick: the tick count advances, the last tick's character events are cleared (those raised
    /// after its <see cref="Act"/> become this tick's first) and every living
    /// fighter's brain (its <see cref="Fighter.Driver"/> while it has one) decides on the world as the last tick left it
    /// (a fighter a brain spawns meanwhile thinks from the next tick).
    /// </summary>
    public void Think()
    {
        Tick++;
        _events.Clear();
        _itemEvents.Clear();
        _events.AddRange(_late);
        _late.Clear();
        _acted = false;
        _intents.Clear();
        // A brain may run scripts that delete fighters or spawn new ones (a path's script point, level 13's
        // patrolscript0100 deleting the one who runs it): the fighters present at the start think, unless removed by then.
        _thinking.Clear();
        _thinking.AddRange(_fighters);
        foreach (var f in _thinking)
            if (_fighters.Contains(f)) _intents[f] = f.Alive ? (f.Driver ?? f.Brain).Think(this, f) : CombatIntent.None;
        _thinking.Clear();
    }

    /// <summary>
    /// The second half: fighters prepare their intents (one added since <see cref="Think"/> has none), move, are pushed
    /// apart and shoot; particles step, attacks land, the attack tokens follow the hits and items fall.
    /// </summary>
    public void Act()
    {
        foreach (var f in _fighters) f.Prepare(_intents.TryGetValue(f, out var intent) ? intent : CombatIntent.None);
        _intents.Clear();
        foreach (var f in _fighters) f.Move();
        Separate();
        foreach (var f in _fighters) f.Moved();
        foreach (var f in _fighters) f.Shoot();
        _shots.Clear();
        Particles.Step();
        _hits.Clear();
        foreach (var (attacker, victim, attack, part, frame, contact) in _hitTest.Find(_fighters, Level))
            Apply(attacker, victim, attack, part, frame, contact);
        foreach (var f in _fighters)
        {
            if (f.ThrownBy is not { } thrower || f.ApplySelfDamage() is not (> 0 and var damage)) continue;
            var part = new TramAttack(BoneMask.None, 0, AttackFlags.Unblockable, (ushort)damage, (ushort)f.Controller.PoseFrame,
                (ushort)f.Controller.PoseFrame, f.Controller.Animation.Type, 0, 0, 0, 0, 0);
            var hit = new HitEvent(Tick, thrower, f, f.Controller.Animation, part, f.Controller.PoseFrame, HitOutcome.Thrown, damage, null);
            thrower.LastHit = f.LastHit = hit;
            _hits.Add(hit);
            MeleeImpacts.Apply(Particles, hit);
        }
        AnimationParticles.Step(Particles, _fighters);
        DaodanParticles.Step(Particles, _fighters);
        MeleeTokens.Step(this);
        foreach (var item in _items) item.Step(Level, Settings);
        _items.RemoveAll(i => i.Gone);
        _acted = true;
    }

    internal void RecordShot(ShotEvent shot) => _shots.Add(shot);

    /// <summary>The fighter does nothing in this tick's <see cref="Act"/> (what it thought is dropped): <c>begin_cutscene</c> stands the player still.</summary>
    internal void CancelIntent(Fighter fighter) => _intents.Remove(fighter);

    internal void RecordEvent(CharacterEvent e) => (_acted ? _late : _events).Add(e);

    /// <summary>What the fighters did with items in the last tick (R-ItemSounds), in the order it happened.</summary>
    public IReadOnlyList<ItemEvent> ItemEvents => _itemEvents;

    internal void RecordItem(ItemEvent e) => _itemEvents.Add(e);

    /// <summary>
    /// A landed part: blocked (R-Block, then the victim's block roll if it has one) or a hit with its damage, knockback and
    /// reaction (all apply, R-Trade).
    /// </summary>
    private void Apply(Fighter attacker, Fighter victim, MoveAnimation attack, TramAttack part, int frame, MeleeContact contact)
    {
        if (!victim.Alive) return;   // a second hit on the same tick finds her dead
        if (victim.DownHitTaken && Reactions.StanceOf(victim.Controller) == Stance.Fallen)
        {
            // R-FallenOnce: one hit per knockdown; the rest glance off without damage, reaction or knockback.
            var glance = new HitEvent(Tick, attacker, victim, attack, part, frame, HitOutcome.Blocked, 0, null, contact);
            attacker.LastHit = victim.LastHit = glance;
            _hits.Add(glance);
            return;
        }
        bool blocked = Reactions.Blocks(victim, attacker, part, Settings.BlockAngle) && victim.BlockFilter?.Invoke(attacker) != false;
        var (damage, reaction) = blocked ? victim.BlockHit(attacker, part) : victim.TakeHit(attacker, part);
        var hit = new HitEvent(Tick, attacker, victim, attack, part, frame, blocked ? HitOutcome.Blocked : HitOutcome.Hit, damage, reaction,
            contact);
        attacker.LastHit = victim.LastHit = hit;
        _hits.Add(hit);
        MeleeImpacts.Apply(Particles, hit);   // R-MeleeImpact
    }

    /// <summary>
    /// Character collision: overlapping cylinders (radius = capsule radius, from the feet to the capsule top) are pushed
    /// apart along the line between them, half each, through the level; what a wall stops one of them from taking, the
    /// other takes.
    /// </summary>
    private void Separate()
    {
        for (int pass = 0; pass < Settings.SeparationPasses; pass++)
        {
            bool moved = false;
            for (int i = 0; i < _fighters.Count; i++)
            for (int j = i + 1; j < _fighters.Count; j++)
            {
                var a = _fighters[i];
                var b = _fighters[j];
                if (!a.Collides || !b.Collides || Overlap(a, b) is not { } overlap) continue;
                a.TouchCloak();   // R-Cloak
                b.TouchCloak();
                var away = Away(a, b);
                a.Controller.Push(-away * overlap / 2, Level);
                b.Controller.Push(away * overlap / 2, Level);
                if (Overlap(a, b) is { } left) b.Controller.Push(away * left, Level);
                if (Overlap(a, b) is { } still) a.Controller.Push(-away * still, Level);
                moved = true;
            }
            if (!moved) break;
        }
    }

    /// <summary>How far two fighters' cylinders overlap horizontally (null: apart, or no vertical overlap).</summary>
    public static float? Overlap(Fighter a, Fighter b)
    {
        float aBottom = a.Position.Y, aTop = aBottom + a.Controller.Shape.Top;
        float bBottom = b.Position.Y, bTop = bBottom + b.Controller.Shape.Top;
        if (aBottom >= bTop || bBottom >= aTop) return null;
        float overlap = a.Controller.Shape.Radius + b.Controller.Shape.Radius - Vector2.Distance(a.Ground, b.Ground);
        return overlap > 1e-3f ? overlap + 1e-3f : null;
    }

    /// <summary>The unit direction from a to b; when they stand on the same spot, a's facing decides (deterministic).</summary>
    private static Vector2 Away(Fighter a, Fighter b)
    {
        var d = a.Toward(b);
        return d.LengthSquared() > 1e-8f ? Vector2.Normalize(d) : a.Forward;
    }
}

/// <summary>What happened to a character (R-Hurt, R-Death): it took damage, died, or was defeated (Task 13's unkillable characters).</summary>
public enum CharacterEventKind { Hurt, Died, Defeated }

/// <summary>A character event of the tick, with whoever caused it (null: a fall, the level, a script).</summary>
public readonly record struct CharacterEvent(Fighter Fighter, CharacterEventKind Kind, Fighter? Cause);

/// <summary>
/// What a fighter did with an item (R-ItemSounds): used a hypo; a hypo key press refused because health is (over) full,
/// or refused for want of a hypo; a power-up taken; a power-up refused at the carry limit (<see cref="ItemEvent.PowerUp"/>
/// set for the power-up kinds).
/// </summary>
public enum ItemEventKind { HypoUsed, HealthFull, Refused, Received }

/// <summary>An item event of the tick (R-ItemSounds).</summary>
public readonly record struct ItemEvent(Fighter Fighter, ItemEventKind Kind, PowerUpKind? PowerUp = null);
