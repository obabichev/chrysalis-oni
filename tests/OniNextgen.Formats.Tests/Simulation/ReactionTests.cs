using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Reactions, knockback, get-ups, health and death (combat.md §4, §7 and the §9 oracles).</summary>
public class ReactionTests
{
    /// <summary>Konoko attacks with <paramref name="type"/> (forced from <paramref name="from"/>) and returns the first hit.</summary>
    private static HitEvent Attack(CombatDriver d, Fighter attacker, T type, S from = S.Standing, int ticks = 80)
    {
        attacker.Controller.TryStart(type, from, force: true);
        return FirstHit(d, ticks) ?? throw new Xunit.Sdk.XunitException($"{type} did not hit");
    }

    private static HitEvent? FirstHit(CombatDriver d, int ticks)
    {
        HitEvent? first = null;
        d.Run(ticks, w => first ??= w.Hits.FirstOrDefault());
        return first;
    }

    /// <summary>
    /// An unblockable jab that reaches 80 units (type Special1, every bone in a line), so a retreating victim stays in
    /// reach and her combat idle (which can block) does not stop it.
    /// </summary>
    private static readonly FighterSetup LongArm = new()
    {
        Name = "long arm", Shape = StickHitShape.Instance,
        Moves = new MovementSet(CombatAnimations.Konoko().Animations.Append(CombatAnimations.Anim("long_jab", T.Special1, S.Standing,
            S.Standing, 16, reach: 80, attacks: new[] { CombatAnimations.Part(8, 11, 4, T.HitHead, hitLength: 2,
                flags: Formats.Templates.AttackFlags.Unblockable, bones: Formats.Templates.BoneMask.All) }))),
    };

    [Fact]
    public void A_jab_gives_the_head_hit_with_two_ticks_of_hit_stun()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        a.Controller.TryStart(T.Punch, force: true);
        d.Run(8);
        var hit = Assert.Single(d.World.Hits);
        Assert.Equal(T.HitHead, hit.Reaction);
        Assert.Equal("KONCOMhit_head1", b.Controller.Animation.ShortName);
        d.Hold(b, new CombatIntent(Move(South)));
        d.Run(2);
        Assert.Equal("KONCOMhit_head1", b.Controller.Animation.ShortName);   // stunned for the hit length (2)
        d.Run(1);
        Assert.Equal("KONOKOrun1stepa", b.Controller.Animation.ShortName);   // then a move may interrupt the hit
        Assert.True(b.InCombat && a.InCombat);
    }

    [Fact]
    public void A_knockdown_lays_her_down_on_her_back_and_she_lies_until_she_gets_up()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        var hit = Attack(d, a, T.Punch3, ticks: 120);
        Assert.Equal(T.KnockdownHead, hit.Reaction);
        Assert.Equal(S.FallenBack, b.Controller.State);
        Assert.Equal("KONCOMfallen_back", b.Controller.Animation.ShortName);
        Assert.Equal(Stance.Fallen, Reactions.StanceOf(b.Controller));

        d.Hold(b, new CombatIntent(Move(new Vector2(0, -1))));   // b faces −Z: forward
        d.Run(1);
        Assert.Equal("KONCOMgetup_fw", b.Controller.Animation.ShortName);
        Assert.True(b.Controller.Invulnerable);
        d.Hold(b, CombatIntent.None);
        d.Run(60);
        Assert.Equal(S.Standing, b.Controller.State);
    }

    [Fact]
    public void From_behind_the_behind_reactions_play_and_knockdowns_end_on_the_front()
    {
        var (d, a, b) = CombatDriver.Duel(12, bFacing: 0);   // b faces away from a
        Assert.Equal(T.KnockdownHeadBehind, Attack(d, a, T.Punch3, ticks: 140).Reaction);
        Assert.Equal(S.FallenFront, b.Controller.State);

        var (e, x, y) = CombatDriver.Duel(12, bFacing: 0);
        Assert.Equal(T.HitHeadBehind, Attack(e, x, T.Punch).Reaction);
    }

    [Fact]
    public void A_long_light_hit_staggers_for_its_hit_length_and_a_short_one_is_cut_at_30()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        var hit = Attack(d, a, T.KickForward, ticks: 30);   // kick_fw: HitHead, hit length 61
        Assert.Equal(T.Stagger, hit.Reaction);
        int start = hit.Tick;
        d.Hold(b, new CombatIntent(Move(South)));
        d.Run(start + 60 - d.World.Tick);
        Assert.Equal("KONCOMstagger1", b.Controller.Animation.ShortName);   // locked for 61 ticks
        d.Run(2);
        Assert.Equal("KONOKOrun1stepa", b.Controller.Animation.ShortName);

        var (e, x, y) = CombatDriver.Duel(12);
        var low = Attack(e, x, T.KickLow, ticks: 40);       // kick_low1: HitFoot, 21 → 30 ticks
        Assert.Equal(T.Stagger, low.Reaction);
        e.Run(low.Tick + 29 - e.World.Tick);
        Assert.Equal("KONCOMstagger1", y.Controller.Animation.ShortName);
        e.Run(1);
        Assert.NotEqual("KONCOMstagger1", y.Controller.Animation.ShortName);   // cut at 30, the animation lasts 60
        Assert.Equal(S.Standing, y.Controller.State);
    }

    [Fact]
    public void Crouching_victims_get_the_crouch_hit_and_lying_victims_the_fallen_hit()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: true)));
        d.Run(20);
        Assert.Equal(T.HitCrouch, Attack(d, a, T.Punch).Reaction);

        var (e, x, y) = CombatDriver.Duel(12);
        y.Controller.TryStart(T.KnockdownFoot, force: true);   // slides back only 3.6 units, so the jab still reaches
        e.Run(55);
        Assert.Equal("KONCOMfallen_back", y.Controller.Animation.ShortName);
        Assert.Equal(T.HitFallen, Attack(e, x, T.Punch).Reaction);
        Assert.Equal(S.FallenBack, y.Controller.State);
    }

    [Fact]
    public void A_lying_victim_takes_one_hit_and_further_hits_are_blocked_until_she_is_up_again()
    {
        var d = new CombatDriver();                                         // the long arm reaches her wherever she slides
        var a = d.Add(Vector3.Zero, 0, setup: LongArm);
        var b = d.Add(new Vector3(0, 0, 12), MathF.PI, team: Teams.Syndicate);
        b.Controller.TryStart(T.KnockdownFoot, force: true);
        d.Run(55);
        var first = Attack(d, a, T.Special1);
        Assert.Equal(HitOutcome.Hit, first.Outcome);
        Assert.Equal(T.HitFallen, first.Reaction);
        Assert.True(b.DownHitTaken);
        int health = b.Health;

        var second = Attack(d, a, T.Special1);                            // R-FallenOnce
        Assert.Equal(HitOutcome.Blocked, second.Outcome);
        Assert.Equal(0, second.Damage);
        Assert.Null(second.Reaction);
        Assert.Equal(health, b.Health);
        Assert.Equal(S.FallenBack, b.Controller.State);

        d.Press(b, direction: North);                                       // she faces −Z: gets up backward, toward a
        d.Run(100);
        Assert.Equal(Stance.Standing, Reactions.StanceOf(b.Controller));
        Assert.False(b.DownHitTaken);
        b.Controller.TryStart(T.KnockdownFoot, force: true);               // a new knockdown allows one more hit
        d.Run(55);
        Assert.Equal(HitOutcome.Hit, Attack(d, a, T.Special1).Outcome);
    }

    [Fact]
    public void Knockback_pushes_the_victim_0_4_times_the_damage_over_8_ticks()
    {
        // A victim with no reaction animations, so nothing but the knockback moves her.
        var plain = new FighterSetup { Name = "plain", Moves = MoveAnimations.Konoko(), Shape = StickHitShape.Instance };
        var (d, a, b) = CombatDriver.Duel(12, b: plain);
        a.Controller.TryStart(T.Punch3, force: true);
        var before = b.Position;
        var positions = new List<float>();
        HitEvent? hit = null;
        d.Run(30, w =>
        {
            hit ??= w.Hits.FirstOrDefault();
            positions.Add(b.Position.Z);
        });
        Assert.NotNull(hit);
        Assert.Null(hit.Reaction);
        Assert.Equal(before.Z + 0.4f * 10, b.Position.Z, 3);                 // comb_p_p_p: 10 damage → 4 units
        int first = positions.FindIndex(z => z > before.Z + 1e-4f);
        Assert.Equal(before.Z + 4, positions[first + 7], 3);                  // all of it in 8 ticks
        Assert.True(positions[first] - before.Z > positions[first + 7] - positions[first + 6], "it slows down");
    }

    [Fact]
    public void Ten_four_point_hits_kill_a_forty_point_fighter_and_the_dead_stay_down()
    {
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0, setup: LongArm);
        var striker = d.Add(new Vector3(0, 0, 12), MathF.PI, team: Teams.Syndicate, health: 40);
        for (int i = 1; i <= 10; i++)
        {
            Assert.True(striker.Alive, $"dead before jab {i}");
            Attack(d, a, T.Special1, ticks: 40);
            Assert.Equal(40 - 4 * i, striker.Health);
        }
        Assert.False(striker.Alive);
        Assert.Equal(T.KnockdownHead, striker.LastHit!.Reaction);   // R-Death: the head hit's knockdown
        d.Hold(striker, new CombatIntent(Move(North), Punch: true));
        d.Run(600);
        Assert.Contains(striker.Controller.State, new[] { S.FallenBack, S.FallenFront });
        Assert.Equal("KONCOMfallen_back", striker.Controller.Animation.ShortName);

        // The dead ignore hits and do not block the living.
        a.Controller.TryStart(T.Special1, force: true);
        Assert.Null(FirstHit(d, 30));
        Assert.False(striker.Collides);
    }

    [Fact]
    public void Two_lethal_hits_on_the_same_tick_kill_once()
    {
        var d = new CombatDriver();
        var a = d.Add(new Vector3(0, 0, -12), 0, setup: LongArm);
        var b = d.Add(new Vector3(0, 0, 12), MathF.PI, team: 0, setup: LongArm);   // a's teammate: they do not hit each other
        var victim = d.Add(Vector3.Zero, 0, team: Teams.Syndicate, health: 3);
        a.Controller.TryStart(T.Special1, force: true);
        b.Controller.TryStart(T.Special1, force: true);
        var hits = new List<HitEvent>();
        d.Run(30, w => hits.AddRange(w.Hits));
        var lethal = Assert.Single(hits);                                       // the second finds her dead and is dropped
        Assert.Equal(3, lethal.Damage);
        Assert.False(victim.Alive);
        Assert.Equal(0, victim.Health);
    }

    [Fact]
    public void Lying_down_a_press_gets_up_with_an_attack_and_back_plus_kick_turns_round()
    {
        var (d, a, b) = CombatDriver.Duel(30);
        b.Controller.TryStart(T.KnockdownHead, force: true);
        d.Run(50);
        d.Press(b, punch: true);
        d.Run(1);
        Assert.Equal("KONCOMgetup_kick_fw2", b.Controller.Animation.ShortName);

        var (e, x, y) = CombatDriver.Duel(30);
        y.Controller.TryStart(T.KnockdownHead, force: true);
        e.Run(50);
        e.Press(y, kick: true, direction: North);   // y faces −Z: north is behind her
        e.Run(1);
        Assert.Equal("KONCOMgetup_kick_bk", y.Controller.Animation.ShortName);
        e.Run(50);
        Assert.Equal(0f, y.Facing, 3);   // turned round by the kick's final rotation
    }

    [Fact]
    public void In_the_air_a_hit_only_hurts_and_a_knockdown_waits_for_the_landing()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Jump: true)));
        d.Run(10);
        Assert.False(b.Controller.OnFloor);
        d.Hold(b, CombatIntent.None);
        var hit = Attack(d, a, T.Punch3, ticks: 20);
        Assert.Null(hit.Reaction);
        Assert.Equal(190, b.Health);
        var played = new List<string>();
        d.Run(120, _ => played.Add(b.Controller.Animation.ShortName));
        Assert.Contains("KONOKOknockdown1", played);                          // landed into the knockdown
        Assert.DoesNotContain(played, n => n.Contains("land"));
        Assert.Equal(S.FallenBack, b.Controller.State);
    }

    [Fact]
    public void A_knockdown_in_the_air_shows_at_once_and_ends_in_the_landing()
    {
        // Playtest 4: Barabas jumped, took a knockdown with no reaction and fell 10 to 37 ticks later, "without reason".
        var (d, a, b) = CombatDriver.Duel(12);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Jump: true)));
        d.Run(10);
        d.Hold(b, CombatIntent.None);
        Assert.False(b.Controller.OnFloor);
        a.Controller.TryStart(T.Punch3, force: true);
        d.RunUntil(() => d.World.Hits.Any());
        Assert.False(b.Controller.OnFloor);
        Assert.Equal(T.FallingFlail, b.Controller.Animation.Type);   // flails from the blow on
        d.RunUntil(() => b.Controller.OnFloor);
        d.Run(1);
        Assert.Equal(T.KnockdownHead, b.Controller.Animation.Type);
    }

    [Fact]
    public void A_knockdown_on_the_way_up_from_the_floor_knocks_her_down_where_she_stands()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        a.Controller.TryStart(T.Punch3, force: true);
        // Her jump's start plays (state Flying, still on the floor) when the blow lands.
        int frame = a.Controller.Animation.Attacks[0].Start;
        d.Run(frame - 3);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Jump: true)));
        HitEvent? hit = null;
        d.Run(4, w => hit ??= w.Hits.FirstOrDefault());
        d.Hold(b, CombatIntent.None);
        Assert.NotNull(hit);
        Assert.True(b.Controller.OnFloor);
        Assert.Equal(T.KnockdownHead, hit!.Reaction);
    }

    [Fact]
    public void Knockdown_resistant_classes_take_light_hits_instead()
    {
        var tough = new FighterSetup
        {
            Name = "tough", Moves = CombatAnimations.Konoko(), Shape = StickHitShape.Instance,
            Stats = CombatStats.Konoko with { KnockdownResistant = true },
        };
        var (d, a, b) = CombatDriver.Duel(12, b: tough);
        Assert.Equal(T.HitHead, Attack(d, a, T.Punch3).Reaction);
    }

    [Fact]
    public void Combat_mode_lasts_the_fight_mode_time_after_the_last_hit()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        var hit = Attack(d, a, T.Punch);
        Assert.True(b.InCombat);
        d.Run(hit.Tick + 300 - d.World.Tick);
        Assert.False(b.InCombat);
        Assert.Equal(Formats.Templates.AnimationVarient.None, b.Controller.Varient & Formats.Templates.AnimationVarient.Combat);
    }
}
