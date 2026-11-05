namespace OniNextgen.Simulation;

/// <summary>
/// The attack tokens of a fight (ruling D8, ai.md §4.2 "Tokens and spacing" [L]): every melee AI fighting a target hand
/// to hand joins that target's fight (one fight per target, its attackers in the order they joined); the fight has
/// <see cref="Count"/> tokens (the BSL variable <c>ai2_spacing_cookies</c>, 2). A token is asked for whenever the AI is
/// about to choose a technique (<see cref="Request"/>): a free one is taken and lasts <see cref="InitialTicks"/>; a
/// holder keeps it until it runs out and then gives it up if anyone waits (else it is renewed). Every point of melee
/// damage its holder deals adds <see cref="PerDamageDealt"/> ticks, every point it takes removes
/// <see cref="PerDamageTaken"/> (<see cref="Step"/>). Starting a technique that needs no token, finding nothing to do,
/// lying on the floor or standing passive gives it up when someone waits (<see cref="Release"/>); leaving the fight
/// (another target, out of melee, death, removal) returns it at once, and a dead or removed target ends its fight.
/// An AI in no fight, or with spacing switched off (<see cref="Enabled"/>, <c>ai2_spacing_enable</c>), always may attack.
/// Characters that do not fight hand to hand (gunmen, the player) never join.
/// </summary>
public sealed partial class MeleeTokens
{
    /// <summary>A token lasts this many ticks from when it is taken (the original's 180 [L]).</summary>
    public const int InitialTicks = 180;

    /// <summary>Ticks added to a holder's token per point of melee damage it deals [L].</summary>
    public const int PerDamageDealt = 10;

    /// <summary>Ticks taken from a holder's token per point of melee damage it takes [L].</summary>
    public const int PerDamageTaken = 6;

    private sealed class Fight(Fighter target)
    {
        public Fighter Target { get; } = target;
        public List<Fighter> Attackers { get; } = new();
        public int InUse;
    }

    private sealed class Entry(Fight fight)
    {
        public Fight Fight { get; } = fight;
        public bool Holds;
        public int ExpiresAt;
    }

    // Fights by their target's id (the hash's order); each attacker's place.
    private readonly SortedDictionary<int, Fight> _fights = new();
    private readonly Dictionary<Fighter, Entry> _entries = new();

    /// <summary>Tokens per fight (<c>ai2_spacing_cookies</c>).</summary>
    public int Count { get; set; } = 2;

    /// <summary>Tokens are dealt out at all (<c>ai2_spacing_enable</c>); off: every AI always may attack.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The spacing choice weighs its techniques by position (<c>ai2_spacing_weights</c>; <see cref="MeleeChooser.SpacingWeight"/>).</summary>
    public bool Weights { get; set; } = true;

    /// <summary><paramref name="attacker"/> fights <paramref name="target"/> hand to hand: it joins that fight (leaving any other) without a token.</summary>
    public void Join(Fighter attacker, Fighter target)
    {
        if (_entries.TryGetValue(attacker, out var entry))
        {
            if (entry.Fight.Target == target) return;
            Leave(attacker);
        }
        if (!_fights.TryGetValue(target.Id, out var fight)) _fights[target.Id] = fight = new Fight(target);
        fight.Attackers.Add(attacker);
        _entries[attacker] = new Entry(fight);
    }

    /// <summary><paramref name="attacker"/> leaves its fight, returning its token; an empty fight ends.</summary>
    public void Leave(Fighter attacker)
    {
        if (!_entries.Remove(attacker, out var entry)) return;
        if (entry.Holds) entry.Fight.InUse--;
        entry.Fight.Attackers.Remove(attacker);
        if (entry.Fight.Attackers.Count == 0) _fights.Remove(entry.Fight.Target.Id);
    }

    /// <summary>
    /// Asks for a token at <paramref name="tick"/>: true when it holds one now. A holder keeps its token until it runs
    /// out; then, if someone waits, it gives it up (false), else the token is renewed. Without a token it takes a free
    /// one. In no fight, or with tokens switched off: true.
    /// </summary>
    public bool Request(Fighter attacker, int tick)
    {
        if (!Enabled || !_entries.TryGetValue(attacker, out var entry)) return true;
        if (entry.Holds)
        {
            if (entry.ExpiresAt > tick) return true;
            if (Release(entry)) return false;
        }
        else if (entry.Fight.InUse < Count)
        {
            entry.Holds = true;
            entry.Fight.InUse++;
        }
        else return false;
        entry.ExpiresAt = tick + InitialTicks;
        return true;
    }

    /// <summary>Gives up the token of <paramref name="attacker"/>, if it holds one and someone in its fight waits for one.</summary>
    public void Release(Fighter attacker)
    {
        if (_entries.TryGetValue(attacker, out var entry)) Release(entry);
    }

    /// <summary>Whether <paramref name="attacker"/> holds a token now.</summary>
    public bool Holds(Fighter attacker) => _entries.TryGetValue(attacker, out var entry) && entry.Holds;

    /// <summary>The tick its token runs out (−1: it holds none).</summary>
    public int ExpiresAt(Fighter attacker) => _entries.TryGetValue(attacker, out var entry) && entry.Holds ? entry.ExpiresAt : -1;

    /// <summary>The target of the fight <paramref name="attacker"/> is in, or null.</summary>
    public Fighter? TargetOf(Fighter attacker) => _entries.TryGetValue(attacker, out var entry) ? entry.Fight.Target : null;

    /// <summary>How many attackers fight <paramref name="target"/> hand to hand.</summary>
    public int Attackers(Fighter target) => _fights.TryGetValue(target.Id, out var fight) ? fight.Attackers.Count : 0;

    /// <summary>The attackers fighting <paramref name="target"/>, in the order they joined.</summary>
    public IReadOnlyList<Fighter> Members(Fighter target) =>
        _fights.TryGetValue(target.Id, out var fight) ? fight.Attackers : Array.Empty<Fighter>();

    /// <summary>The attackers holding a token against <paramref name="target"/>, in the order they joined.</summary>
    public IReadOnlyList<Fighter> Holders(Fighter target) => Members(target).Where(Holds).ToList();

    /// <summary>A melee hit: its attacker's token lasts <see cref="PerDamageDealt"/> ticks longer per point, its victim's <see cref="PerDamageTaken"/> shorter.</summary>
    public void Damaged(Fighter attacker, Fighter victim, int damage)
    {
        if (damage <= 0) return;
        if (_entries.TryGetValue(attacker, out var a) && a.Holds) a.ExpiresAt += PerDamageDealt * damage;
        if (_entries.TryGetValue(victim, out var v) && v.Holds) v.ExpiresAt -= PerDamageTaken * damage;
    }

    /// <summary>
    /// After the tick's hits (<see cref="CombatWorld.Act"/>): each melee hit's damage adjusts the tokens
    /// (<see cref="Damaged"/>); a dead or removed attacker leaves its fight; a dead or removed target ends its fight.
    /// </summary>
    public void Step(CombatWorld world)
    {
        foreach (var hit in world.Hits) Damaged(hit.Attacker, hit.Victim, hit.Damage);
        if (_entries.Count == 0) return;
        foreach (var fight in _fights.Values.ToList())
        {
            if (!Present(world, fight.Target))
            {
                foreach (var attacker in fight.Attackers.ToList()) Leave(attacker);
                continue;
            }
            foreach (var attacker in fight.Attackers.ToList())
                if (!Present(world, attacker)) Leave(attacker);
        }
    }

    public void Clear()
    {
        _fights.Clear();
        _entries.Clear();
    }

    public void Hash(StateHasher h)
    {
        h.Add(Count);
        h.Add((Enabled ? 1 : 0) | (Weights ? 2 : 0));
        h.Add(_fights.Count);
        foreach (var (id, fight) in _fights)
        {
            h.Add(id);
            h.Add(fight.Attackers.Count);
            foreach (var attacker in fight.Attackers)
            {
                var entry = _entries[attacker];
                h.Add(attacker.Id);
                h.Add(entry.Holds ? entry.ExpiresAt : -1);
            }
        }
    }

    /// <summary>Gives the token up when the fight has more attackers than tokens in use; true when it did.</summary>
    private static bool Release(Entry entry)
    {
        if (!entry.Holds || entry.Fight.Attackers.Count <= entry.Fight.InUse) return false;
        entry.Holds = false;
        entry.Fight.InUse--;
        return true;
    }

    private static bool Present(CombatWorld world, Fighter f) => f.Alive && world.Fighters.Contains(f);
}
