using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>How sure an AI is about a contact (R-Knowledge): dead (its character died) &lt; forgotten &lt; weak &lt; strong &lt; definite.</summary>
public enum ContactStrength { Dead, Forgotten, Weak, Strong, Definite }

/// <summary>What told an AI about a contact (R-Knowledge; the noise types, the two sightings, the hits, an alarm, a script's order).</summary>
public enum ContactKind
{
    UnimportantSound, InterestingSound, DangerSound, MeleeSound, GunshotSound, Glimpse, Sight, HitMelee, HitGun, Alarm, Forced,
}

/// <summary>How much a contact matters (R-Knowledge): friendly &lt; hostile &lt; hostile that threatens us &lt; a forced target.</summary>
public enum ContactPriority { Friendly, Hostile, HostileThreat, Forced }

/// <summary>
/// What an AI knows about one character, or (<see cref="Character"/> null) about the source of sounds without a cause
/// (R-Knowledge, ai.md §2.3). Times are on the AI's clock.
/// </summary>
public sealed partial class AiContact
{
    internal AiContact(Fighter? character, int clock)
    {
        Character = character;
        FirstPostedAt = clock;
    }

    /// <summary>The character, null for the anonymous sound contact.</summary>
    public Fighter? Character { get; }

    /// <summary>Where it was last perceived (the cause's position for a heard noise).</summary>
    public Vector3 LastKnown { get; internal set; }

    public ContactStrength Strength { get; internal set; } = ContactStrength.Forgotten;

    /// <summary>The highest strength it ever had.</summary>
    public ContactStrength Highest { get; internal set; } = ContactStrength.Forgotten;

    /// <summary>What told the AI about it last.</summary>
    public ContactKind Kind { get; internal set; }

    public ContactPriority Priority { get; internal set; }

    /// <summary>When the strength was last set or refreshed (its decay counts from here).</summary>
    public int ChangedAt { get; internal set; }

    public int FirstPostedAt { get; }

    /// <summary>It was ever a definite contact (sight, a hit in melee, a close fight, a forced target).</summary>
    public bool EverDefinite { get; internal set; }

    /// <summary>It hurt the AI (a hit was posted), and when last.</summary>
    public bool HurtUs { get; internal set; }

    public int HurtAt { get; internal set; } = -1;
}

/// <summary>The class's memory and alert-decay timers in ticks (ONCC; ai.md §1.2: OniSplit's HostileThreat and FriendlyThreat timers).</summary>
public sealed record AiTimers(int ContactDefinite, int ContactStrong, int ContactWeak, int AlertHigh, int AlertMedium, int AlertLow)
{
    public static AiTimers From(OnccAi ai) => new(ai.ContactDefiniteTicks, ai.ContactStrongTicks, ai.ContactWeakTicks,
        ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks);
}

/// <summary>
/// R-Knowledge (ai.md §2.3): an AI's contacts, one per character plus one anonymous contact for sounds without a cause
/// (the original keeps a single one [L]). A post never lowers a contact's strength; an equal or stronger post refreshes
/// its decay timer; every post moves its last known position and kind and can only raise its priority; a hit marks it as
/// having hurt us and makes it a threat. Unless the AI is omniscient, a contact decays one step after the class timer of
/// its strength without a refresh (definite → strong after 180, strong → weak after 900, weak → forgotten after 3600 for
/// every class of levels 1–4), checked every tick (the original checks every 60 ticks of game time, so its decays land
/// up to 59 ticks later [L]). A dead character's contact becomes <see cref="ContactStrength.Dead"/>, omniscient or not.
/// Forgotten and dead contacts are kept (the AI has met them). <see cref="Contacts"/> is sorted by priority, strength,
/// hurt-us (all descending), then the character's <see cref="Fighter.Id"/> (the anonymous contact last), then age.
/// </summary>
public sealed partial class AiKnowledge
{
    /// <summary>A melee or gunshot noise this close to the hearer's eye is a definite contact [L].</summary>
    public const float DefiniteSoundDistance = 40;

    private readonly AiTimers _timers;
    private readonly bool _omniscient;
    private readonly List<AiContact> _contacts = new();

    public AiKnowledge(AiTimers timers, bool omniscient)
    {
        _timers = timers;
        _omniscient = omniscient;
    }

    public IReadOnlyList<AiContact> Contacts => _contacts;

    /// <summary>The most important contact, null when it knows nobody.</summary>
    public AiContact? Top => _contacts.Count > 0 ? _contacts[0] : null;

    /// <summary>The contact on <paramref name="character"/> (null: the anonymous one), null when there is none.</summary>
    public AiContact? Find(Fighter? character)
    {
        foreach (var c in _contacts)
            if (c.Character == character) return c;
        return null;
    }

    /// <summary>New knowledge about <paramref name="character"/> (null: a sound without a cause) at <paramref name="at"/>.</summary>
    public AiContact Post(ContactKind kind, ContactStrength strength, Vector3 at, Fighter? character, ContactPriority priority, int clock)
    {
        var c = Find(character);
        if (c is null)
        {
            c = new AiContact(character, clock) { Priority = priority };
            _contacts.Add(c);
        }
        if (priority > c.Priority) c.Priority = priority;
        c.Kind = kind;
        c.LastKnown = at;
        if (strength > c.Highest) c.Highest = strength;
        if (strength >= c.Strength)
        {
            c.Strength = strength;
            c.ChangedAt = clock;
        }
        if (strength == ContactStrength.Definite) c.EverDefinite = true;
        if (kind is ContactKind.HitMelee or ContactKind.HitGun)
        {
            c.HurtUs = true;
            c.HurtAt = clock;
            if (c.Priority < ContactPriority.HostileThreat) c.Priority = ContactPriority.HostileThreat;
        }
        Sort();
        return c;
    }

    /// <summary>Being hit by <paramref name="attacker"/>: a definite (melee) or strong (gun) contact at its position [L].</summary>
    public AiContact Hurt(Fighter attacker, bool melee, int clock) =>
        Post(melee ? ContactKind.HitMelee : ContactKind.HitGun, melee ? ContactStrength.Definite : ContactStrength.Strong,
            attacker.Position, attacker, ContactPriority.HostileThreat, clock);

    /// <summary>Decay to <paramref name="clock"/>: dead characters' contacts die, others weaken on their timers.</summary>
    public void Step(int clock)
    {
        bool changed = false;
        foreach (var c in _contacts)
        {
            if (c.Strength <= ContactStrength.Forgotten) continue;
            if (c.Character is { Alive: false })
            {
                c.Strength = ContactStrength.Dead;
                c.ChangedAt = clock;
                changed = true;
            }
            else if (!_omniscient && clock - c.ChangedAt >= Timer(c.Strength))
            {
                c.Strength--;
                c.ChangedAt = clock;
                changed = true;
            }
        }
        if (changed) Sort();
    }

    /// <summary>Sets <paramref name="contact"/>'s priority, up or down (a forced target that is no longer one).</summary>
    public void Prioritize(AiContact contact, ContactPriority priority)
    {
        contact.Priority = priority;
        Sort();
    }

    /// <summary>The character left the world: its contact is dropped.</summary>
    public void Remove(Fighter character)
    {
        int i = _contacts.FindIndex(c => c.Character == character);
        if (i >= 0) _contacts.RemoveAt(i);
    }

    public void Clear() => _contacts.Clear();

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_contacts.Count);
        foreach (var c in _contacts)
        {
            hasher.Add(c.Character?.Id ?? -1);
            hasher.Add(c.LastKnown);
            hasher.Add((int)c.Strength);
            hasher.Add((int)c.Highest);
            hasher.Add((int)c.Kind);
            hasher.Add((int)c.Priority);
            hasher.Add(c.ChangedAt);
            hasher.Add(c.FirstPostedAt);
            hasher.Add(c.EverDefinite ? 1 : 0);
            hasher.Add(c.HurtUs ? 1 : 0);
            hasher.Add(c.HurtAt);
        }
    }

    private int Timer(ContactStrength strength) => strength switch
    {
        ContactStrength.Definite => _timers.ContactDefinite,
        ContactStrength.Strong => _timers.ContactStrong,
        _ => _timers.ContactWeak,
    };

    private void Sort() => _contacts.Sort(static (a, b) =>
    {
        int r = b.Priority.CompareTo(a.Priority);
        if (r == 0) r = b.Strength.CompareTo(a.Strength);
        if (r == 0) r = b.HurtUs.CompareTo(a.HurtUs);
        if (r == 0) r = (a.Character?.Id ?? int.MaxValue).CompareTo(b.Character?.Id ?? int.MaxValue);
        if (r == 0) r = a.FirstPostedAt.CompareTo(b.FirstPostedAt);
        return r;
    });
}
