using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Attack input, combos and pauses (throws-and-inputs.md §3–4 and its §9 oracles), on Konoko's synthetic set.</summary>
public class AttackTests
{
    /// <summary>One fighter alone; <paramref name="script"/> gives its intent per tick (1 = first tick).</summary>
    private static (CombatDriver Driver, Fighter Konoko, List<string> Played) Solo(Func<int, CombatIntent> script)
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        d.Scripts[k.Id] = script;
        var played = new List<string>();
        return (d, k, played);
    }

    private static List<string> Run(CombatDriver d, Fighter f, List<string> played, int ticks)
    {
        d.Run(ticks, _ => played.Add(f.Controller.Animation.ShortName));
        return played;
    }

    /// <summary>The tick (1-based) on which <paramref name="name"/> started.</summary>
    private static int StartOf(List<string> played, string name) => played.IndexOf(name) + 1;

    private static CombatIntent P(Vector2 dir = default, bool crouch = false) => new(new MovementIntent(dir, Crouch: crouch), Punch: true);
    private static CombatIntent K(Vector2 dir = default, bool crouch = false) => new(new MovementIntent(dir, Crouch: crouch), Kick: true);
    private static CombatIntent Hold(Vector2 dir = default, bool crouch = false) => new(new MovementIntent(dir, Crouch: crouch));

    [Fact]
    public void A_second_punch_during_the_jab_follows_exactly_at_its_end_through_the_direct_link()
    {
        var (d, k, played) = Solo(t => t is 1 or 6 ? P() : CombatIntent.None);
        Run(d, k, played, 40);
        Assert.Equal(1, StartOf(played, "KONCOMcomb_p"));
        Assert.Equal(17, StartOf(played, "KONCOMcomb_p_p"));   // the jab's 16 frames, then at once
        Assert.Equal(T.Punch2, k.Attacks.LastAttack);
    }

    [Fact]
    public void The_combo_tree_follows_PPP_PPK_KKK_and_KK_forward_K()
    {
        static List<string> Chain(Func<int, CombatIntent> script, int ticks)
        {
            var (d, k, played) = Solo(script);
            return Run(d, k, played, ticks).Distinct().Where(n => n.StartsWith("KONCOMcomb")).ToList();
        }
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" }, Chain(t => t is 1 or 10 or 25 ? P() : CombatIntent.None, 100));
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_k" }, Chain(t => t is 1 or 10 ? P() : t == 25 ? K() : CombatIntent.None, 120));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_k" }, Chain(t => t is 1 or 20 or 45 ? K() : CombatIntent.None, 140));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_kfw" }, Chain(t => t is 1 or 20 ? K() : t == 45 ? K(North) : CombatIntent.None, 160));
    }

    [Fact]
    public void Kick3Fw_is_not_linked_so_it_waits_for_the_one_tick_pause_and_blends_over_8()
    {
        var (d, k, played) = Solo(t => t is 1 or 20 ? K() : t == 45 ? K(North) : CombatIntent.None);
        int kfw = 0;
        d.Run(120, w =>
        {
            played.Add(k.Controller.Animation.ShortName);
            if (kfw == 0 && k.Controller.Animation.ShortName == "KONCOMcomb_k_k_kfw") kfw = w.Tick;
        });
        int kk = StartOf(played, "KONCOMcomb_k_k");
        Assert.Equal(kk + 33 + 1, kfw);                       // comb_k_k's 33 frames, its 1-tick soft pause, then Kick3Fw
        Assert.Equal(8, k.Controller.BlendLength);            // from the pause's idle: the default blend, not the link's 2
    }

    [Fact]
    public void A_punch_then_a_kick_is_two_separate_attacks_because_there_is_no_PK_combo()
    {
        var (d, k, played) = Solo(t => t == 1 ? P() : t == 6 ? K() : CombatIntent.None);
        Run(d, k, played, 60);
        Assert.Equal(17, StartOf(played, "KONCOMcomb_k"));
        Assert.DoesNotContain(played, n => n.StartsWith("KONCOMcomb_k_k") || n == "KONCOMcomb_p_p");
    }

    [Fact]
    public void After_P_P_with_no_third_press_no_attack_starts_for_the_12_tick_soft_pause_and_a_late_press_starts_a_new_chain()
    {
        var (d, k, played) = Solo(t => t is 1 or 6 ? P() : t == 40 ? P() : CombatIntent.None);
        Run(d, k, played, 80);
        int pp = StartOf(played, "KONCOMcomb_p_p");           // tick 17; it ends after tick 37
        Assert.Equal(17, pp);
        Assert.Equal(pp + 21 + 12, played.IndexOf("KONCOMcomb_p", pp) + 1);   // pause 38..49, the press of tick 40 waits
        Assert.DoesNotContain("KONCOMcomb_p_p_p", played);    // pressed after the end: a new chain
        Assert.All(played.Skip(pp + 21 - 1).Take(12), n => Assert.StartsWith("KONOKOidle", n));   // she stands meanwhile
    }

    [Fact]
    public void Movement_does_not_start_during_the_pause()
    {
        var (d, k, played) = Solo(t => t is 1 or 6 ? P() : t > 20 ? Hold(North) : CombatIntent.None);
        Run(d, k, played, 60);
        int end = StartOf(played, "KONCOMcomb_p_p") + 21;
        Assert.Equal(end + 12, StartOf(played, "KONOKOrun1stepa"));
    }

    [Fact]
    public void Direction_attacks_and_R_DirFirst()
    {
        var (fd, fk, fp) = Solo(t => t == 1 ? P(North) : Hold(North));
        Run(fd, fk, fp, 3);
        Assert.Equal("KONCOMpunch_fw", fp[0]);

        // Forward held for a few ticks first: the forward punch replaces the first run step (RunStart(A)).
        var (sd, sk, sp) = Solo(t => t == 4 ? P(North) : Hold(North));
        Run(sd, sk, sp, 6);
        Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrun1stepa", "KONOKOrun1stepa", "KONCOMpunch_fw" }, sp.Take(4));

        // Left held one tick before the press (locked on, so left is a sidestep): no PunchLeft from the sidestep start,
        // so it is served from Standing at once with a 6-frame blend.
        var target = new Vector2(0, 1);
        var (ld, lk, lp) = Solo(t => t == 2
            ? new CombatIntent(new MovementIntent(West, Face: target), Punch: true)
            : new CombatIntent(new MovementIntent(West, Face: target)));
        Run(ld, lk, lp, 3);
        Assert.Equal(new[] { "KONOKOss_lt_1stepa", "KONCOMpunch_lt" }, lp.Take(2));
        Assert.Equal(6, lk.Controller.BlendLength);

        var (bd, bk, bp) = Solo(t => t == 1 ? K(South) : CombatIntent.None);
        Run(bd, bk, bp, 2);
        Assert.Equal("KONCOMkick_bk", bp[0]);
    }

    [Fact]
    public void Crouch_moves_low_attacks_and_the_rising_attacks()
    {
        // Crouch held + punch while going down (CrouchStart): the low punch, then its recovery.
        var (ld, lk, lp) = Solo(t => t == 6 ? P(crouch: true) : Hold(crouch: true));
        Run(ld, lk, lp, 70);
        Assert.Contains("KONCOMpunch_lowa", lp);
        Assert.True(lp.IndexOf("KONCOMpunch_lowb") > lp.IndexOf("KONCOMpunch_lowa"));

        // Crouch pressed and kick 2 ticks later (R-CrouchTiming): the standing sweep, not a crouched kick.
        var (sd, sk, sp) = Solo(t => t == 3 ? K(crouch: true) : t >= 1 ? Hold(crouch: true) : CombatIntent.None);
        Run(sd, sk, sp, 5);
        Assert.Contains("KONCOMkick_low1", sp);

        // Fully crouched: the crouched low punch.
        var (cd, ck, cp) = Solo(t => t == 30 ? P(crouch: true) : Hold(crouch: true));
        Run(cd, ck, cp, 32);
        Assert.Equal("KONCOMcrouch_punch1", cp[^1]);

        // Crouch, release, punch while standing up: Rising Fury from CrouchStart.
        var (rd, rk, rp) = Solo(t => t <= 30 ? Hold(crouch: true) : t == 32 ? P() : CombatIntent.None);
        Run(rd, rk, rp, 34);
        Assert.Equal("KONCOMpunch_heavy", rp[^1]);
    }

    [Fact]
    public void Back_step_or_sidestep_then_forward_kick_is_the_Willow_or_Twister_kick()
    {
        var face = new Vector2(0, 1);
        var (d, k, played) = Solo(t => t <= 3
            ? new CombatIntent(new MovementIntent(South, Face: face))
            : t == 4 ? new CombatIntent(new MovementIntent(North, Face: face), Kick: true) : new CombatIntent(new MovementIntent(Vector2.Zero, Face: face)));
        Run(d, k, played, 20);
        Assert.Equal(new[] { "KONOKOrun_bk_1stepa", "KONCOMbk_fw_kick" }, played.Distinct().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(2));
        Assert.Equal(15, StartOf(played, "KONCOMbk_fw_kick"));   // the press waits for the atomic first back step (14 frames)

        // Sidestep left, then forward + kick: the Twister kick from the first sidestep's to state.
        var (td, tk, tp) = Solo(t => t <= 3
            ? new CombatIntent(new MovementIntent(West, Face: face))
            : t == 4 ? new CombatIntent(new MovementIntent(North, Face: face), Kick: true) : new CombatIntent(new MovementIntent(Vector2.Zero, Face: face)));
        Run(td, tk, tp, 20);
        Assert.Equal(new[] { "KONOKOss_lt_1stepa", "KONCOMlt_fw_kick" }, tp.Distinct().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(2));
    }

    [Fact]
    public void Running_and_air_attacks()
    {
        var (rd, rk, rp) = Solo(t => t == 60 ? P(North) : Hold(North));
        Run(rd, rk, rp, 61);
        Assert.Equal("KONOKOrun_punch", rp[^1]);

        var jump = new CombatIntent(new MovementIntent(North, Jump: true));
        var (ad, ak, ap) = Solo(t => t < 40 ? Hold(North) : t == 40 ? jump : t == 50 ? P() : Hold());
        Run(ad, ak, ap, 52);
        Assert.Equal("KONOKOjump_fw_punch", ap[^1]);
        Assert.False(ak.Controller.OnFloor);

        var (bd, bk, bp) = Solo(t => t < 40 ? Hold(North) : t == 40 ? jump : t == 50 ? P(South) : Hold());
        Run(bd, bk, bp, 52);
        Assert.Equal("KONOKOjump_bk_punch", bp[^1]);
    }

    [Fact]
    public void A_press_during_a_busy_animation_waits_for_it_and_a_press_with_no_attack_is_dropped()
    {
        // Pressed while the atomic run step plays out of a jump landing: served when it may be.
        var (d, k, played) = Solo(t => t == 1 ? K() : t == 3 ? P() : CombatIntent.None);
        Run(d, k, played, 40);
        Assert.Equal(31, StartOf(played, "KONCOMcomb_p"));   // the kick's 30 frames, then the jab (P after K: no combo)

        // Sidestepping right and punching has no animation in this set (no ss_rt_punch): dropped, nothing happens later.
        var face = new Vector2(0, 1);
        var (hd, hk, hp) = Solo(t => new CombatIntent(new MovementIntent(t < 60 ? East : Vector2.Zero, Face: face), Punch: t == 30));
        Run(hd, hk, hp, 90);
        Assert.Equal("KONOKOss_rt_rt", hp[29]);
        Assert.DoesNotContain(hp, n => n.Contains("punch"));
        Assert.Null(hk.Attacks.Pending);
    }

    [Fact]
    public void An_attack_starts_facing_where_she_is_turning_to_face()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var east = new Vector2(1, 0);                             // to her left (+X), 90° off her facing
        d.Scripts[k.Id] = t => new CombatIntent(new MovementIntent(Vector2.Zero, Face: east), Punch: t == 1);
        d.Run(1);
        Assert.Equal("KONCOMcomb_p", k.Controller.Animation.ShortName);
        Assert.Equal(MathF.PI / 2, k.Facing, 4);
    }
}
