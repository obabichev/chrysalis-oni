using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Target switching and losing the target (ai.md §4.1; rulings "Target switching", "Losing the target", D9).</summary>
public class TargetSwitchTests
{
    /// <summary>A Syndicate guard at the origin (the brain's body, armed when told) fighting Konoko 100 units ahead (−Z).</summary>
    private static (AiBrain Brain, Fighter Guard, Fighter Konoko, CombatDriver D) Fight(bool armed = false)
    {
        var (brain, guard, konoko, d) = AiBrainTests.Setup();
        brain.Body = guard;
        if (armed) guard.Arm(new Weapon(WeaponClasses.Pistol(), 10));
        brain.Tick();
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.Same(konoko, brain.CombatTarget);
        return (brain, guard, konoko, d);
    }

    private static void Ticks(AiBrain brain, Fighter self, int n)
    {
        for (int i = 0; i < n; i++)
        {
            brain.Tick();
            brain.Think(self, false, false);
        }
    }

    [Fact]
    public void A_nearer_definite_hostile_takes_over_below_0_8_of_the_distance()
    {
        var (brain, guard, konoko, d) = Fight();
        var other = d.Add(new Vector3(0, 0, -85), 0, team: Teams.Konoko);
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, AiBrain.CombatCheckPeriod);
        Assert.Same(konoko, brain.CombatTarget);                  // 85 > 0.8 × 100
        other.Controller.Teleport(new Vector3(0, 0, -79));
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, AiBrain.CombatCheckPeriod);
        Assert.Same(other, brain.CombatTarget);                    // 79 < 80
        Assert.Equal(AiState.Combat, brain.State);
    }

    [Fact]
    public void A_target_it_has_not_hurt_for_150_ticks_gives_way_to_a_nearer_one()
    {
        var (brain, guard, konoko, d) = Fight();
        var other = d.Add(new Vector3(0, 0, -95), 0, team: Teams.Konoko);
        for (int i = 0; i < AiBrain.SwitchUnhitTicks - 10; i++)
        {
            brain.Tick();
            if (i % 30 == 0) { brain.See(konoko, Sighting.Sight, true); brain.See(other, Sighting.Sight, true); }
            if (i % 60 == 0) brain.Damaged(konoko);
            brain.Think(guard, false, false);
        }
        Assert.Same(konoko, brain.CombatTarget);                  // hurt within the last 150 ticks
        for (int i = 0; i < AiBrain.SwitchUnhitTicks + AiBrain.CombatCheckPeriod; i++)
        {
            brain.Tick();
            if (i % 30 == 0) { brain.See(konoko, Sighting.Sight, true); brain.See(other, Sighting.Sight, true); }
            brain.Think(guard, false, false);
        }
        Assert.Same(other, brain.CombatTarget);                    // 150 ticks without hurting her, and the other is nearer
    }

    [Fact]
    public void A_gunman_prefers_its_melee_attacker_for_90_ticks()
    {
        var (brain, guard, konoko, d) = Fight(armed: true);
        var brawler = d.Add(new Vector3(0, 0, -200), 0, team: Teams.Konoko);   // farther than her
        brain.See(brawler, Sighting.Sight, true);
        brain.Hurt(brawler, melee: true);
        Ticks(brain, guard, AiBrain.CombatCheckPeriod);
        Assert.Same(brawler, brain.CombatTarget);
        // Unarmed, the same hit does not pull it over (only a gunman prefers its melee attacker).
        var (unarmed, guard2, _, d2) = Fight();
        var brawler2 = d2.Add(new Vector3(0, 0, -200), 0, team: Teams.Konoko);
        unarmed.See(brawler2, Sighting.Sight, true);
        unarmed.Hurt(brawler2, melee: true);
        Ticks(unarmed, guard2, AiBrain.CombatCheckPeriod);
        Assert.NotSame(brawler2, unarmed.CombatTarget);
    }

    [Fact]
    public void A_forced_target_is_never_switched()
    {
        var (brain, guard, konoko, d) = AiBrainTests.Setup();
        brain.Body = guard;
        brain.Tick();
        brain.Force(konoko);
        var other = d.Add(new Vector3(0, 0, -10), 0, team: Teams.Konoko);
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, 150);   // within the forced contact's 180 definite ticks
        Assert.Same(konoko, brain.CombatTarget);
    }

    [Fact]
    public void Losing_sight_waits_the_lost_contact_delay_then_pursues_from_where_the_target_is_now()
    {
        // D9 [L]: the definite contact decays after 180 ticks unseen; the AI waits LostContactDelay (180), then pursues
        // from her actual position, not from where it last saw her.
        var (brain, guard, konoko, _) = Fight();
        var seenAt = konoko.Position;
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + 1);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.True(brain.LostSince >= 0);
        Assert.Equal("lost contact", brain.Activity);
        konoko.Controller.Teleport(new Vector3(60, 0, -140));
        Ticks(brain, guard, OnccAi.Default.LostContactDelay - 2);
        Assert.Equal(AiState.Combat, brain.State);
        Ticks(brain, guard, 3);
        Assert.Equal(AiState.Pursuit, brain.State);
        Assert.Equal(konoko.Position, brain.Focus!.LastKnown);
        Assert.NotEqual(seenAt, brain.Focus.LastKnown);
    }

    [Fact]
    public void Seen_again_during_the_delay_it_fights_on()
    {
        var (brain, guard, konoko, _) = Fight();
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + 30);
        Assert.True(brain.LostSince >= 0);
        brain.See(konoko, Sighting.Sight, true);
        Ticks(brain, guard, 1);
        Assert.Equal(-1, brain.LostSince);
        Assert.Equal("fight", brain.Activity);
        Ticks(brain, guard, OnccAi.Default.LostContactDelay);
        Assert.Equal(AiState.Combat, brain.State);
    }

    [Fact]
    public void A_switch_does_not_arm_a_second_wild_shot()
    {
        // Review M1: the wild shot is the first pull of a combat; a switch is no new combat.
        var (brain, guard, konoko, d) = AiBrainTests.Setup(AiBrainTests.Profile(CharacterAlert.Low));
        brain.CanPlay = _ => true;
        brain.Body = guard;
        brain.Tick();
        brain.See(konoko, Sighting.Sight, true);
        Assert.True(brain.WildShotDue);
        brain.WildShotDue = false;   // the body took it over
        var other = d.Add(new Vector3(0, 0, -20), 0, team: Teams.Konoko);
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, AiBrain.CombatCheckPeriod);
        Assert.Same(other, brain.CombatTarget);
        Assert.False(brain.WildShotDue);
    }

    [Fact]
    public void A_gunman_stays_on_its_melee_attacker_though_another_is_nearer()
    {
        // Review M2: the target is the attacker: no flapping between it and a nearer contact for its 90 ticks.
        var (brain, guard, konoko, d) = Fight(armed: true);
        var near = d.Add(new Vector3(0, 0, -20), 0, team: Teams.Konoko);
        brain.See(near, Sighting.Sight, true);
        brain.Hurt(near, melee: true);       // the same priority as Konoko, who hit it last
        brain.Hurt(konoko, melee: true);
        for (int i = 0; i < AiBrain.MeleePreferTicks - 1; i++)
        {
            Ticks(brain, guard, 1);
            Assert.Same(konoko, brain.CombatTarget);
        }
    }

    [Fact]
    public void The_melee_preference_ends_after_90_ticks()
    {
        // Review M6: seen all along, the attacker 200 units away; past its 90 ticks the rule no longer holds.
        var (brain, guard, konoko, d) = Fight(armed: true);
        var brawler = d.Add(new Vector3(0, 0, -200), 0, team: Teams.Konoko);
        brain.See(brawler, Sighting.Sight, true);
        brain.Hurt(brawler, melee: true);
        Ticks(brain, guard, AiBrain.MeleePreferTicks - 1);
        Assert.Same(brawler, brain.MeleeAttacker);
        Ticks(brain, guard, 1);
        Assert.Null(brain.MeleeAttacker);
    }

    [Fact]
    public void Death_forgetting_or_another_contact_during_the_delay_ends_it()
    {
        // Review M6. Its target dies during the delay.
        var (brain, guard, konoko, _) = Fight();
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + 5);
        Assert.True(brain.LostSince >= 0);
        konoko.SetHealth(0);
        Ticks(brain, guard, 2);
        Assert.Equal(-1, brain.LostSince);
        Assert.NotEqual("lost contact", brain.Activity);
        // It is forgotten during the delay.
        (brain, guard, konoko, _) = Fight();
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + 5);
        Assert.True(brain.LostSince >= 0);
        brain.Forget(konoko);
        Assert.Equal(-1, brain.LostSince);
        Assert.Equal(AiState.Job, brain.State);
        // Another definite contact during the delay is fought at once.
        (brain, guard, konoko, var d) = Fight();
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + 5);
        Assert.True(brain.LostSince >= 0);
        var other = d.Add(new Vector3(0, 0, -150), 0, team: Teams.Konoko);
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, 1);
        Assert.Same(other, brain.CombatTarget);
        Assert.Equal(-1, brain.LostSince);
    }

    [Fact]
    public void A_cloaked_target_is_looked_for_where_it_was_last_seen()
    {
        // Ruling: ours (ai.md §4.1): D9's true position is not given away while she is unseen.
        var (brain, guard, konoko, d) = Fight();
        var seenAt = konoko.Position;
        konoko.Inventory.Cloaks = 100000;
        d.Run(Fighter.CloakHideTicks + 1);
        Assert.True(konoko.Unseen);
        konoko.Controller.Teleport(new Vector3(60, 0, -140));
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + OnccAi.Default.LostContactDelay + 2);
        Assert.Equal(AiState.Pursuit, brain.State);
        Assert.Equal(seenAt, brain.Focus!.LastKnown);
    }
}
