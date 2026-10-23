using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Knowledge (ai.md §2.3): contacts, their strength, decay, priority and order.</summary>
public class AiKnowledgeTests
{
    /// <summary>striker_easy_1's memory and alert timers (ai.md §8).</summary>
    private static readonly AiTimers Timers = AiTimers.From(OnccAi.Default);

    /// <summary>Three Konoko-like fighters on a flat floor (ids 0, 1, 2).</summary>
    private static (CombatDriver D, Fighter A, Fighter B, Fighter C) Three()
    {
        var d = new CombatDriver();
        return (d, d.Add(new Vector3(0, 0, 100), 0, team: Teams.Syndicate), d.Add(new Vector3(50, 0, 0), 0, team: Teams.Syndicate),
            d.Add(new Vector3(-50, 0, 0), 0, team: Teams.Syndicate));
    }

    [Fact]
    public void A_contact_decays_definite_to_strong_to_weak_to_forgotten_after_180_900_3600()
    {
        Assert.Equal(new AiTimers(180, 900, 3600, 3600, 18000, 36000), Timers);
        var (_, a, _, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var c = k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, clock: 10);

        var steps = new List<(int Clock, ContactStrength Strength)>();
        var last = c.Strength;
        for (int clock = 11; clock <= 10 + 180 + 900 + 3600 + 5; clock++)
        {
            k.Step(clock);
            if (c.Strength != last) steps.Add((clock, last = c.Strength));
        }
        Assert.Equal(new[]
        {
            (190, ContactStrength.Strong), (1090, ContactStrength.Weak), (4690, ContactStrength.Forgotten),
        }, steps);
        Assert.Equal(ContactStrength.Definite, c.Highest);
        Assert.True(c.EverDefinite);
        Assert.Same(c, k.Find(a));          // a forgotten contact is kept (it was seen before)
        Assert.Equal(4690, c.ChangedAt);
    }

    [Fact]
    public void A_refresh_restarts_the_decay_and_never_lowers_the_strength()
    {
        var (_, a, _, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var c = k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 0);
        for (int clock = 1; clock <= 170; clock++) k.Step(clock);

        // A weaker post moves the last known position and the kind, but neither lowers the strength nor refreshes the timer.
        var c2 = k.Post(ContactKind.InterestingSound, ContactStrength.Strong, new Vector3(5, 0, 5), a, ContactPriority.HostileThreat, 170);
        Assert.Same(c, c2);
        Assert.Equal((ContactStrength.Definite, ContactKind.InterestingSound, new Vector3(5, 0, 5), 0),
            (c.Strength, c.Kind, c.LastKnown, c.ChangedAt));
        for (int clock = 171; clock <= 180; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Strong, c.Strength);    // decayed on time

        // An equal or stronger post refreshes the timer.
        k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 200);
        for (int clock = 201; clock <= 379; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Definite, c.Strength);
        k.Step(380);
        Assert.Equal(ContactStrength.Strong, c.Strength);
        Assert.Equal(0, c.FirstPostedAt);
    }

    [Fact]
    public void Omniscient_contacts_never_decay()
    {
        var (_, a, _, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: true);
        var c = k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.HostileThreat, 0);
        for (int clock = 1; clock <= 10000; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Weak, c.Strength);
        a.SetHealth(0);
        k.Step(10001);
        Assert.Equal(ContactStrength.Dead, c.Strength);   // death still counts
    }

    [Fact]
    public void A_dead_characters_contact_becomes_dead()
    {
        var (_, a, b, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var ca = k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 0);
        var cb = k.Post(ContactKind.Sight, ContactStrength.Definite, b.Position, b, ContactPriority.HostileThreat, 0);
        Assert.Same(ca, k.Top);
        a.SetHealth(0);
        Assert.False(a.Alive);
        k.Step(1);
        Assert.Equal((ContactStrength.Dead, 1), (ca.Strength, ca.ChangedAt));
        Assert.Same(cb, k.Top);           // the dead sort last
        for (int clock = 2; clock <= 5000; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Dead, ca.Strength);   // dead stays dead
        Assert.Equal(ContactStrength.Forgotten, cb.Strength);
    }

    [Fact]
    public void Contacts_sort_by_priority_strength_hurt_then_id()
    {
        var d = new CombatDriver();
        var f = Enumerable.Range(0, 6).Select(i => d.Add(new Vector3(20 * i, 0, 0), 0, team: Teams.Syndicate)).ToArray();
        var k = new AiKnowledge(Timers, omniscient: false);
        k.Post(ContactKind.Sight, ContactStrength.Definite, f[0].Position, f[0], ContactPriority.Friendly, 0);
        k.Post(ContactKind.Glimpse, ContactStrength.Weak, f[1].Position, f[1], ContactPriority.Hostile, 0);
        k.Post(ContactKind.Glimpse, ContactStrength.Weak, f[2].Position, f[2], ContactPriority.HostileThreat, 0);
        k.Post(ContactKind.GunshotSound, ContactStrength.Strong, f[3].Position, f[3], ContactPriority.HostileThreat, 0);
        k.Post(ContactKind.GunshotSound, ContactStrength.Strong, f[4].Position, f[4], ContactPriority.HostileThreat, 0);
        k.Hurt(f[5], melee: false, clock: 0);                                          // strong, hurt us
        k.Post(ContactKind.Forced, ContactStrength.Weak, f[1].Position, f[1], ContactPriority.Forced, 1);
        k.Post(ContactKind.InterestingSound, ContactStrength.Strong, new Vector3(9, 0, 9), null, ContactPriority.Hostile, 1);

        // forced > hostile threat > hostile > friendly; then definite > strong > weak; then hurt us; then id; then age.
        Assert.Equal(new Fighter?[] { f[1], f[5], f[3], f[4], f[2], null, f[0] }, k.Contacts.Select(c => c.Character).ToArray());
        Assert.Same(f[1], k.Top!.Character);
        Assert.Equal(ContactPriority.Forced, k.Top.Priority);
    }

    [Fact]
    public void An_anonymous_sound_contact_has_no_character()
    {
        var k = new AiKnowledge(Timers, omniscient: false);
        var c = k.Post(ContactKind.DangerSound, ContactStrength.Strong, new Vector3(1, 2, 3), null, ContactPriority.Hostile, 5);
        Assert.Null(c.Character);
        Assert.Equal(new Vector3(1, 2, 3), c.LastKnown);

        // The original keeps one anonymous contact: a second sound without a cause updates it [L].
        var again = k.Post(ContactKind.InterestingSound, ContactStrength.Weak, new Vector3(4, 5, 6), null, ContactPriority.Hostile, 6);
        Assert.Same(c, again);
        Assert.Single(k.Contacts);
        Assert.Equal((ContactStrength.Strong, new Vector3(4, 5, 6), ContactKind.InterestingSound), (c.Strength, c.LastKnown, c.Kind));
        for (int clock = 7; clock <= 5 + 900 + 3600; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Forgotten, c.Strength);
    }

    [Fact]
    public void Removing_a_character_drops_its_contact()
    {
        var (_, a, b, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 0);
        k.Post(ContactKind.Glimpse, ContactStrength.Weak, b.Position, b, ContactPriority.HostileThreat, 0);
        k.Remove(a);
        Assert.Null(k.Find(a));
        Assert.Same(b, k.Top!.Character);
        k.Remove(a);                       // nothing left to remove
        k.Clear();
        Assert.Empty(k.Contacts);
        Assert.Null(k.Top);
    }

    [Fact]
    public void Being_hit_posts_definite_for_melee_and_strong_for_guns()
    {
        var (_, a, b, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var melee = k.Hurt(a, melee: true, clock: 3);
        var gun = k.Hurt(b, melee: false, clock: 4);
        Assert.Equal((ContactKind.HitMelee, ContactStrength.Definite, true, 3, a.Position, ContactPriority.HostileThreat),
            (melee.Kind, melee.Strength, melee.HurtUs, melee.HurtAt, melee.LastKnown, melee.Priority));
        Assert.Equal((ContactKind.HitGun, ContactStrength.Strong, true, 4, b.Position, ContactPriority.HostileThreat),
            (gun.Kind, gun.Strength, gun.HurtUs, gun.HurtAt, gun.LastKnown, gun.Priority));

        // A hit raises a known contact's priority to a threat and marks it; it never lowers the strength.
        var (_, x, _, _) = Three();
        var c = k.Post(ContactKind.Sight, ContactStrength.Definite, x.Position, x, ContactPriority.Hostile, 5);
        Assert.False(c.HurtUs);
        k.Hurt(x, melee: false, clock: 6);
        Assert.Equal((ContactStrength.Definite, ContactPriority.HostileThreat, true, 6), (c.Strength, c.Priority, c.HurtUs, c.HurtAt));
    }

    [Fact]
    public void Knowledge_hash_changes_with_any_contact_field()
    {
        var (_, a, _, _) = Three();
        ulong Hash(Action<AiKnowledge> change)
        {
            var k = new AiKnowledge(Timers, omniscient: false);
            k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.Hostile, 0);
            change(k);
            var h = new StateHasher();
            k.Hash(h);
            return h.Value;
        }
        var hashes = new[]
        {
            Hash(_ => { }),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position + Vector3.UnitX, a, ContactPriority.Hostile, 0)),
            Hash(k => k.Post(ContactKind.Sight, ContactStrength.Weak, a.Position, a, ContactPriority.Hostile, 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Strong, a.Position, a, ContactPriority.Hostile, 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.HostileThreat, 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.Hostile, 1)),
            Hash(k => k.Hurt(a, melee: false, clock: 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, null, ContactPriority.Hostile, 0)),
            Hash(k => k.Clear()),
        };
        Assert.Equal(hashes.Length, hashes.Distinct().Count());
        Assert.Equal(Hash(_ => { }), Hash(_ => { }));
    }
}
