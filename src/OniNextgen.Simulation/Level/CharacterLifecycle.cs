using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// R-Death (spec §7.16): bodies never fade; the level's corpse ring (CRSA) keeps the newest dead bodies. Each body that
/// dies takes the newest place; when more than <c>dynamicSlots</c> bodies lie in the ring the oldest is recycled (its
/// character leaves the world). A body that is alive again (revived) or died again is moved out of its old place first.
/// </summary>
public sealed class CorpseRing(int dynamicSlots)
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
/// The character lifecycle of a level (R-Death, R-Delete): in the CharacterEvents phase every death of the tick puts the
/// body in the <see cref="CorpseRing"/> (death-locked characters never enter it) and a recycled body leaves the world
/// (<see cref="CombatWorld.Remove"/>). The ring's size is the level's dynamic corpse slots; a level without a corpse
/// array keeps every body.
/// </summary>
public sealed class CharacterLifecycle(LevelWorld world) : ILevelSystem
{
    public CorpseRing Ring { get; } = new(world.Data.Characters.Corpses.Slots > 0 ? world.Data.Characters.Corpses.Dynamic : int.MaxValue);

    /// <summary>Raised when a recycled body leaves the world.</summary>
    public event Action<Fighter>? Recycled;

    public void Register(CommandRegistry commands) { }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.CharacterEvents) return;
        foreach (var e in world.Combat.CharacterEvents)
        {
            if (e.Kind != CharacterEventKind.Died || e.Fighter.DeathLocked || !world.Combat.Fighters.Contains(e.Fighter)) continue;
            Ring.Died(e.Fighter);
            if (Ring.LastRecycled is not { } body) continue;
            world.Combat.Remove(body);
            Recycled?.Invoke(body);
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(Ring.Bodies.Count);
        foreach (var body in Ring.Bodies) hasher.Add(body.Id);
    }
}
