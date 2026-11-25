using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-PressWindow (throws-and-inputs.md §4): the player's punch and kick presses made while she is busy count only late
/// in the busy animation; earlier ones are dropped. On Konoko's synthetic set: the jab is 16 frames, comb_p_p 21 with a
/// 12-tick soft pause, the kick 30.
/// </summary>
public class PressWindowTests
{
    private static (CombatDriver Driver, Fighter Konoko, List<string> Played) Solo(MeleeBuffer mode, Func<int, CombatIntent> script, int ticks)
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        k.MeleeBuffer = mode;
        d.Scripts[k.Id] = script;
        var played = new List<string>();
        d.Run(ticks, _ => played.Add(k.Controller.Animation.ShortName));
        return (d, k, played);
    }

    private static int StartOf(List<string> played, string name) => played.IndexOf(name) + 1;

    private static List<string> Combos(List<string> played) => played.Distinct().Where(n => n.StartsWith("KONCOMcomb")).ToList();

    private static CombatIntent P(Vector2 dir = default) => new(new MovementIntent(dir), Punch: true);
    private static CombatIntent K(Vector2 dir = default) => new(new MovementIntent(dir), Kick: true);

    /// <summary>The first tick of the jab (started on tick 1, it ends after tick 16) at which a second punch chains.</summary>
    private static int FirstChainingTick(MeleeBuffer mode)
    {
        for (int t = 2; t <= 17; t++)
        {
            int press = t;
            var (_, _, played) = Solo(mode, i => i == 1 || i == press ? P() : CombatIntent.None, 60);
            if (played.Contains("KONCOMcomb_p_p")) return t;
        }
        return -1;
    }

    [Fact]
    public void The_AI_keeps_a_press_from_the_start_of_the_attack()
    {
        Assert.Equal(3, FirstChainingTick(MeleeBuffer.Ai));   // tick 2 only holds the button of tick 1
    }

    [Fact]
    public void The_original_player_press_counts_only_in_the_last_nine_frames_of_the_attack()
    {
        // The original keeps a press when the current frame plus the buffer (8) plus one is not before the end [L]:
        // frames 7..15 of the 16-frame jab, ticks 8..16 here (frame 0 is tick 1).
        Assert.Equal(8, FirstChainingTick(MeleeBuffer.Original));
    }

    [Theory]
    [InlineData(MeleeBuffer.Original)]
    [InlineData(MeleeBuffer.Modern)]
    public void An_early_press_is_dropped_and_nothing_happens_after_the_attack(MeleeBuffer mode)
    {
        var (_, k, played) = Solo(mode, t => t is 1 or 3 ? P() : CombatIntent.None, 60);
        Assert.Equal(new[] { "KONCOMcomb_p" }, Combos(played));
        Assert.Single(played.Select((n, i) => (n, i)), x => x.n == "KONCOMcomb_p" && (x.i == 0 || played[x.i - 1] != "KONCOMcomb_p"));
        Assert.Null(k.Attacks.Pending);
    }

    [Fact]
    public void Several_presses_late_in_the_attack_give_one_next_move()
    {
        // Mashing: three punches in the jab's window. One step follows, not three.
        var (_, _, played) = Solo(MeleeBuffer.Original, t => t is 1 or 10 or 12 or 14 ? P() : CombatIntent.None, 120);
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p" }, Combos(played));
        Assert.Equal(17, StartOf(played, "KONCOMcomb_p_p"));
    }

    [Fact]
    public void The_latest_press_in_the_window_wins()
    {
        // P then K late in the jab: there is no P-K combo, so the kick starts a new chain at the jab's end.
        var (_, _, played) = Solo(MeleeBuffer.Original, t => t == 1 || t == 10 ? P() : t == 14 ? K() : CombatIntent.None, 80);
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_k" }, Combos(played));
        Assert.Equal(17, StartOf(played, "KONCOMcomb_k"));
    }

    [Fact]
    public void A_combo_press_still_counts_up_to_ten_ticks_after_the_attack_ended()
    {
        // The jab has no pause: it ends after tick 16 and she stands. A punch on tick 26 is the second step, one on 28 a new jab.
        var (_, _, late) = Solo(MeleeBuffer.Original, t => t is 1 or 26 ? P() : CombatIntent.None, 80);
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p" }, Combos(late));
        Assert.Equal(26, StartOf(late, "KONCOMcomb_p_p"));
        var (_, _, tooLate) = Solo(MeleeBuffer.Original, t => t is 1 or 28 ? P() : CombatIntent.None, 80);
        Assert.Equal(new[] { "KONCOMcomb_p" }, Combos(tooLate));
    }

    [Theory]
    [InlineData(MeleeBuffer.Original)]
    [InlineData(MeleeBuffer.Modern)]
    public void Human_paced_chains_work_PPP_PPK_KKK_and_KK_forward_K(MeleeBuffer mode)
    {
        // Presses a few ticks before each step ends (about 6 per second), as a player taps.
        List<string> Chain(Func<int, CombatIntent> script) => Combos(Solo(mode, script, 200).Played);
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" }, Chain(t => t is 1 or 12 or 33 ? P() : CombatIntent.None));
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_k" }, Chain(t => t is 1 or 12 ? P() : t == 33 ? K() : CombatIntent.None));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_k" }, Chain(t => t is 1 or 26 or 58 ? K() : CombatIntent.None));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_kfw" },
            Chain(t => t is 1 or 26 ? K() : t == 66 ? K(North) : CombatIntent.None));
    }

    [Theory]
    [InlineData(MeleeBuffer.Original)]
    [InlineData(MeleeBuffer.Modern)]
    public void Mashing_every_four_ticks_still_chains_PPP(MeleeBuffer mode)
    {
        var (_, _, played) = Solo(mode, t => t % 4 == 1 && t < 60 ? P() : CombatIntent.None, 200);
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" }, Combos(played));
    }

    [Fact]
    public void The_original_drops_an_attack_press_during_the_pause()
    {
        // After P,P (soft pause 12, ticks 38..49) a punch on tick 45 is refused; nothing starts at the pause's end.
        var (_, _, played) = Solo(MeleeBuffer.Original, t => t is 1 or 10 or 45 ? P() : CombatIntent.None, 90);
        int pp = StartOf(played, "KONCOMcomb_p_p");
        Assert.Equal(17, pp);
        Assert.Equal(-1, played.IndexOf("KONCOMcomb_p", pp));
    }

    [Fact]
    public void The_original_drops_a_waiting_press_that_is_not_a_link_when_the_attack_ends_into_a_pause()
    {
        // Forward + kick late in comb_p_p (not one of its links): its 12-tick pause refuses it.
        var (_, _, played) = Solo(MeleeBuffer.Original, t => t is 1 or 10 ? P() : t == 33 ? K(North) : CombatIntent.None, 90);
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p" }, Combos(played));
        Assert.DoesNotContain(played, n => n.Contains("kick", StringComparison.OrdinalIgnoreCase) || n.Contains("_k"));
    }

    [Fact]
    public void T_last_attack_is_the_chain_type_for_the_late_combo()
    {
        var (_, k, _) = Solo(MeleeBuffer.Original, t => t == 1 ? P() : CombatIntent.None, 20);
        Assert.Equal(T.Punch, k.Attacks.LastAttack);   // ended after tick 16: still the chain for 10 ticks
    }

    [Fact]
    public void Modern_serves_a_press_from_the_last_ticks_of_the_pause_when_it_ends_and_drops_an_earlier_one()
    {
        // After P,P (it ends after tick 37) the soft pause holds ticks 38..49. A punch on tick 45 is still within the late
        // combo's 10 ticks: the third step on tick 50. One on tick 49 is a new jab then; one on tick 39 nothing.
        var (_, _, late) = Solo(MeleeBuffer.Modern, t => t is 1 or 10 or 45 ? P() : CombatIntent.None, 120);
        int pp = StartOf(late, "KONCOMcomb_p_p");
        Assert.Equal(pp + 21 + 12, StartOf(late, "KONCOMcomb_p_p_p"));
        var (_, _, jab) = Solo(MeleeBuffer.Modern, t => t is 1 or 10 or 49 ? P() : CombatIntent.None, 90);
        Assert.Equal(pp + 21 + 12, jab.IndexOf("KONCOMcomb_p", pp) + 1);
        var (_, _, early) = Solo(MeleeBuffer.Modern, t => t is 1 or 10 or 39 ? P() : CombatIntent.None, 90);
        Assert.Equal(-1, early.IndexOf("KONCOMcomb_p", pp));
    }

    [Fact]
    public void Modern_keeps_a_press_made_late_in_an_attack_through_its_pause()
    {
        // Forward + kick late in comb_p_p (not a link): its 12-tick pause first, then the kick.
        var (_, _, played) = Solo(MeleeBuffer.Modern, t => t is 1 or 10 ? P() : t == 33 ? K(North) : CombatIntent.None, 90);
        int pp = StartOf(played, "KONCOMcomb_p_p");
        Assert.Equal(pp + 21 + 12, played.FindIndex(pp, n => n.Contains("kick", StringComparison.OrdinalIgnoreCase) || n.Contains("_k")) + 1);
    }
}
