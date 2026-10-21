using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Passive blocking (combat.md §5, R-Block and the §9 oracles).</summary>
public class BlockTests
{
    /// <summary>A standing High attack (type Special2) for the crouch-block oracle (the real one is a jump kick).</summary>
    private static readonly FighterSetup HighKicker = new()
    {
        Name = "high kicker", Shape = StickHitShape.Instance,
        Moves = new MovementSet(CombatAnimations.Konoko().Animations.Append(CombatAnimations.Anim("high_kick", T.Special2,
            S.Standing, S.Standing, 40, reach: 15, attacks: new[] { CombatAnimations.Part(15, 20, 10, T.KnockdownHead, flags: AttackFlags.High) }))),
    };

    /// <summary>b locked on a (so in combat mode and facing her), standing in its combat idle for a second.</summary>
    private static (CombatDriver D, Fighter A, Fighter B) Guarded(float distance = 12, FighterSetup? attacker = null, bool crouch = false)
    {
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0, setup: attacker);
        var b = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: crouch), Target: a));
        d.Run(60);
        Assert.True(b.InCombat);
        return (d, a, b);
    }

    private static HitEvent? Attack(CombatDriver d, Fighter attacker, T type, S from = S.Standing, int ticks = 60)
    {
        attacker.Controller.TryStart(type, from, force: true);
        HitEvent? first = null;
        d.Run(ticks, w => first ??= w.Hits.FirstOrDefault());
        return first;
    }

    [Fact]
    public void A_fighter_in_its_combat_idle_blocks_a_jab_with_no_damage_and_is_held_for_the_stun_length()
    {
        var (d, a, b) = Guarded();
        Assert.Equal("KONCOMidle1", b.Controller.Animation.ShortName);   // BlockHigh
        a.Controller.TryStart(T.Punch, force: true);
        var played = new List<string>();
        HitEvent? hit = null;
        d.Run(40, w =>
        {
            hit ??= w.Hits.FirstOrDefault();
            if (hit is not null) played.Add(b.Controller.Animation.ShortName);
        });
        Assert.Equal((HitOutcome.Blocked, 0, T.Block), (hit!.Outcome, hit.Damage, hit.Reaction));
        Assert.Equal(200, b.Health);
        Assert.Equal(new[] { "KONCOMblock1", "KONCOMblock1_id", "KONCOMblock1_end" }, played.Distinct().Take(3));
        // The block starts on the hit tick, then is held for comb_p's stun length (8 ticks) before its exit.
        Assert.Equal(1 + 8, played.TakeWhile(n => n != "KONCOMblock1_end").Count());
    }

    [Fact]
    public void Low_and_unblockable_attacks_get_through_a_standing_block()
    {
        var (d, a, b) = Guarded();
        Assert.Equal(HitOutcome.Hit, Attack(d, a, T.KickLow)!.Outcome);          // kick_low1 is Low

        var (e, x, y) = Guarded();
        Assert.Equal(HitOutcome.Hit, Attack(e, x, T.Kick3Fw)!.Outcome);          // comb_k_k_kfw is Unblockable
    }

    [Fact]
    public void Plain_idles_do_not_block_and_neither_does_a_fighter_turned_30_degrees_away()
    {
        var (d, a, b) = CombatDriver.Duel(12);                                    // no target: plain idle, out of combat
        Assert.Equal(HitOutcome.Hit, Attack(d, a, T.Punch)!.Outcome);
        Assert.True(b.InCombat);                                                  // the first hit puts her in combat mode

        var (e, x, y) = Guarded();
        e.Hold(y, CombatIntent.None);
        y.Controller.SetFacing(MathF.PI + 30 * MathF.PI / 180);                   // 30° off: outside the 20° block angle
        e.Run(1);
        Assert.Equal(HitOutcome.Hit, Attack(e, x, T.Punch)!.Outcome);
    }

    [Fact]
    public void Crouched_in_combat_she_blocks_low_attacks_but_not_high_ones()
    {
        var (d, a, b) = Guarded(crouch: true);
        Assert.Equal(S.Crouch, b.Controller.State);
        a.Controller.TryStart(T.KickLow, force: true);
        var played = new List<string>();
        HitEvent? low = null;
        d.Run(80, w =>
        {
            low ??= w.Hits.FirstOrDefault();
            played.Add(b.Controller.Animation.ShortName);
        });
        Assert.Equal((HitOutcome.Blocked, T.Block), (low!.Outcome, low.Reaction));
        Assert.Equal(new[] { "KONCOMcr_block1", "KONCOMcr_block1_id", "KONCOMcr_block1_end" },
            played.Distinct().Where(n => n.Contains("block")));
        Assert.Equal(S.Crouch, b.Controller.State);                                // left the block crouched

        var (e, x, y) = Guarded(attacker: HighKicker, crouch: true);
        Assert.Equal(HitOutcome.Hit, Attack(e, x, T.Special2)!.Outcome);
    }

    [Fact]
    public void A_half_damage_attack_still_deals_half_when_blocked_and_pushes_half_as_far()
    {
        var (d, a, b) = Guarded(distance: 24);
        var before = b.Position.Z;
        var hit = Attack(d, a, T.Punch, S.CrouchStart, ticks: 30);               // Rising Fury: 20 damage, HalfDamage
        Assert.Equal((HitOutcome.Blocked, 10), (hit!.Outcome, hit.Damage));
        Assert.Equal(190, b.Health);
        Assert.Equal(before + 4f, b.Position.Z, 2);                               // knockback 8, halved; the block barely moves
    }

    [Fact]
    public void A_blocked_attack_with_a_stagger_length_staggers_the_blocker()
    {
        var (d, a, b) = Guarded(distance: 30);
        d.Hold(a, new CombatIntent(Move(North)));
        d.Run(20);
        Assert.Equal(S.RunningRightDown, a.Controller.State is S.RunningLeftDown ? S.RunningRightDown : a.Controller.State);
        d.Hold(a, CombatIntent.None);
        var hit = Attack(d, a, T.RunKick, a.Controller.State, ticks: 40);          // run_kick: stagger 21 when blocked
        Assert.Equal((HitOutcome.Blocked, T.Stagger), (hit!.Outcome, hit.Reaction));
        Assert.Equal(21, b.Controller.HoldTicks + (d.World.Tick - hit.Tick));
    }
}
