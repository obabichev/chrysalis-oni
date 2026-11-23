using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// R-Death (spec §7.16): bodies never fade; the level's corpse ring (CRSA) keeps the newest dead bodies. Each body that
/// dies takes the newest place; when more than <c>dynamicSlots</c> bodies lie in the ring the oldest is recycled (its
/// character leaves the world). A body that is alive again (revived) or died again is moved out of its old place first.
/// </summary>
public sealed partial class CorpseRing(int dynamicSlots)
{
    private readonly List<Fighter> _bodies = new();

    /// <summary>How many bodies the ring keeps (the CRSA slots minus the pre-placed corpses).</summary>
    public int Slots { get; } = Math.Max(0, dynamicSlots);

    /// <summary>The bodies in the ring, oldest first.</summary>
    public IReadOnlyList<Fighter> Bodies => _bodies;

    /// <summary>The body the last <see cref="Died"/> recycled (null when it recycled none).</summary>
    public Fighter? LastRecycled { get; private set; }

    /// <summary>A character died: its body takes the newest place; the oldest goes when the ring is over-full.</summary>
    public void Died(Fighter fighter)
    {
        LastRecycled = null;
        _bodies.Remove(fighter);
        _bodies.RemoveAll(b => b.Alive);
        _bodies.Add(fighter);
        if (_bodies.Count <= Slots) return;
        LastRecycled = _bodies[0];
        _bodies.RemoveAt(0);
    }

    /// <summary>A body that left the world another way (deleted) frees its place.</summary>
    public void Forget(Fighter fighter) => _bodies.Remove(fighter);
}

/// <summary>
/// The character lifecycle of a level (R-Death, R-Delete): in the CharacterEvents phase every death of the tick drops
/// the character's death candy (<see cref="Drop"/>), puts the body in the <see cref="CorpseRing"/> (death-locked
/// characters and the player never enter it) and a recycled body leaves the world (<see cref="CombatWorld.Remove"/>). The ring's size
/// is the level's dynamic corpse slots; a level without a corpse array keeps every body. A class with a death particle
/// creates it where the character dies, and a class with a delete delay leaves no corpse: its body goes after that many
/// ticks (R-DeathParticle: the Mad Bomber's three-second countdown and blast).
/// </summary>
public sealed partial class CharacterLifecycle(LevelWorld world) : ILevelSystem
{
    /// <summary>How far from the body the dropped power-ups appear, in units (the original deviated each by up to 1 at random).</summary>
    public const float DropSpread = 1f;

    /// <summary>The drops are spread round the body by this angle each (radians), so none lands on another.</summary>
    private const float GoldenAngle = 2.3999631f;

    private readonly List<(Fighter Body, int At)> _deleting = new();

    public CorpseRing Ring { get; } = new(world.Data.Characters.Corpses.Slots > 0 ? world.Data.Characters.Corpses.Dynamic : int.MaxValue);

    /// <summary>Raised when a recycled body leaves the world.</summary>
    public event Action<Fighter>? Recycled;

    public void Register(CommandRegistry commands) { }

    /// <summary>
    /// R-VoidFall: how far under the level's own bounding box (AKEV, <see cref="Level.BoundsMin"/>) and its lowest trigger
    /// volume a character is lost. Every floor lies inside the box, so nothing below this has a floor to land on.
    /// </summary>
    public const float VoidMargin = 100f;

    /// <summary>The height under which anything is in the void (R-VoidFall); null for a level without bounds (box-world tests).</summary>
    public float? VoidY => _voidY ??= ComputeVoidY();

    private float? _voidY;   // derived from the level's data, never saved

    private float? ComputeVoidY()
    {
        var level = world.Data.Level;
        if (level.BoundsMin == level.BoundsMax) return null;
        // Some levels put a trigger volume under their box (AE level 12's death falls): the line lies under those too.
        float lowest = level.BoundsMin.Y;
        foreach (var v in world.Data.Objects.Records.TriggerVolumes) lowest = MathF.Min(lowest, MathF.Min(v.Corner.Y, v.Corner.Y + v.Size.Y));
        return lowest - VoidMargin;
    }

    /// <summary>
    /// R-VoidFall: a character under <see cref="VoidY"/> has fallen out of the level and no landing will ever come. A living
    /// one takes all her health as damage (hurt event; [L] the original's long fall) and dies through the usual death path
    /// (die event and script once, the player's death flow), unless a film drives her or a cutscene holds the player (the
    /// script ends its own scene); an invincible one takes none and an unkillable one is defeated (its defeated script
    /// runs, level 12's OutroNinja's outro) and keeps 1: both are held at the line (the harness's player is invincible,
    /// and the level scripts go on); a body is retired as a deleted one is (R-Delete), except the
    /// player's (the death flow ends the level), which is held at the line. Items there go.
    /// </summary>
    private void Void()
    {
        if (VoidY is not { } floor) return;
        foreach (var f in world.Combat.Fighters.ToList())
        {
            if (f.Position.Y >= floor || f.Controller.Driven) continue;
            if (f.Alive && f.Spared?.Invoke() == true) continue;   // a cutscene or a script owns her (level 13's dream lab drops her in one)
            if (f.Alive && !f.Invincible)
            {
                // [L] the original's long fall is ordinary damage of all her health: an unkillable one (a boss) is defeated
                // (its defeated script runs) and lives on with 1, held here; anyone else dies.
                f.TakeScriptDamage(f.Health);
                if (!f.Alive) continue;
            }
            if (f.Alive || f == world.Player) f.Controller.Teleport(new Vector3(f.Position.X, floor, f.Position.Z));   // held at the line: invincible, or the player's body waiting for the death flow
            else world.Characters.Delete(f);
        }
        foreach (var item in world.Combat.Items.ToList())
            if (item.Position.Y < floor) world.Combat.RemoveItem(item);
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Volumes) Void();
        if (phase != LevelPhase.CharacterEvents) return;
        foreach (var e in world.Combat.CharacterEvents)
        {
            if (e.Kind != CharacterEventKind.Died || !world.Combat.Fighters.Contains(e.Fighter)) continue;
            Drop(e.Fighter);
            DeathParticle(e.Fighter);
            if (e.Fighter.DeathLocked || e.Fighter == world.Player) continue;   // her body stays (the death flow ends the level)
            if (e.Fighter.Setup.Death.DeleteDelay is > 0 and var delay)
            {
                _deleting.Add((e.Fighter, world.Tick + delay));
                continue;
            }
            Ring.Died(e.Fighter);
            if (Ring.LastRecycled is not { } body) continue;
            world.Combat.Remove(body);
            Recycled?.Invoke(body);
        }
        for (int i = _deleting.Count - 1; i >= 0; i--)
        {
            var (body, at) = _deleting[i];
            if (world.Tick < at && !body.Alive && world.Combat.Fighters.Contains(body)) continue;
            _deleting.RemoveAt(i);
            if (!body.Alive && world.Combat.Fighters.Contains(body)) world.Characters.Delete(body);   // not if revived or already deleted
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(Ring.Bodies.Count);
        foreach (var body in Ring.Bodies) hasher.Add(body.Id);
        hasher.Add(_deleting.Count);
    }

    /// <summary>
    /// R-DeathParticle: the class's death particle, at the pelvis of the character, upright and unowned (its classes have no
    /// damage owner and no attachment, so it stays there whatever the body does; the height is inferred).
    /// </summary>
    private void DeathParticle(Fighter fighter)
    {
        var particles = world.Combat.Particles;
        if (fighter.Setup.Death.Particle is not { Length: > 0 } name || particles.Library?.Find(name) is not { } cls) return;
        particles.Create(cls, fighter.Position + new Vector3(0, fighter.Controller.PelvisHeight, 0), Quaternion.Identity, Vector3.Zero, owner: null);
    }

    /// <summary>
    /// R-Death's death candy (scripted-characters.md §10.1) [L]: a dying character other than the player drops its
    /// placement's drop counts (clips, cells and hypos one by one, a shield, a cloak) and, unless its placement says
    /// NoAutoDrop, the shield, cloak and LSI it carries; each power-up appears at its pelvis height, spread round it, and
    /// falls. A death-locked character drops too; a revived one drops again when it dies again.
    /// </summary>
    private void Drop(Fighter fighter)
    {
        if (fighter == world.Player) return;
        var kinds = new List<PowerUpKind>();
        var placement = world.Characters.Of(fighter)?.Placement;
        if (placement?.Drops is { } d)
        {
            kinds.AddRange(Enumerable.Repeat(PowerUpKind.Ammo, d.Clips));
            kinds.AddRange(Enumerable.Repeat(PowerUpKind.EnergyCell, d.Cells));
            kinds.AddRange(Enumerable.Repeat(PowerUpKind.Hypo, d.Hypos));
            if (d.Shields > 0) kinds.Add(PowerUpKind.Shield);
            if (d.Cloaks > 0) kinds.Add(PowerUpKind.Invisibility);
        }
        var inv = fighter.Inventory;
        if (placement is null || (placement.Flags & CharacterFlags.NoAutoDrop) == 0)
        {
            if (inv.Shields > 0) kinds.Add(PowerUpKind.Shield);
            if (inv.Cloaks > 0) kinds.Add(PowerUpKind.Invisibility);
            if (inv.Lsi) kinds.Add(PowerUpKind.Lsi);
            inv.Shields = inv.Cloaks = 0;
            inv.Lsi = false;
        }
        var at = fighter.Position + new Vector3(0, fighter.Controller.PelvisHeight, 0);
        for (int i = 0; i < kinds.Count; i++)
        {
            float angle = i * GoldenAngle;
            world.Combat.AddItem(kinds[i], at + new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * DropSpread);
        }
    }
}
