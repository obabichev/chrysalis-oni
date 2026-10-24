using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.MeleeSamples;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The technique weights and the weighted pick (ai.md §4.2 "Choosing a technique", R-MeleeAI), on Konoko's synthetic set.</summary>
public class MeleeChooserTests
{
    private static readonly MeleeWeights Thug = new(2, 0.5f, 1.5f, 1.2f, 0.7f, 0.5f, 2);
    private static readonly MeleeWeights Ninja = Thug with { MustChangeStance = 0.7f };

    /// <summary>The target 10 units straight ahead, open, standing, unarmed, throwable; the AI holds a token, stands, tick 0.</summary>
    private static MeleeSituation At(float distance = 10, TargetGuard guard = TargetGuard.Open, float bearing = 0, float behind = 0,
        float closing = 0, bool crouched = false, bool hasToken = true, bool fallen = false, int tick = 0) =>
        new(distance, bearing, behind, closing, guard, crouched, false, false, true, hasToken, fallen, tick);

    private static MeleeKit Kit(params MeleeTechnique[] actions) => MeleeKit.Compile(Profile(actions), CombatAnimations.KonokoArmed());

    private static readonly MeleeKit Moves = Kit(
        Technique("Combo", 80, Close(), Attack("P"), Attack("PP"), Attack("PPP")),       // KONCOMcomb_p: reach 13.8, first active 8
        Technique("Kfw", 10, Attack("KKKF")),                                            // unblockable, reach 25.4, first active 11
        Technique("Run kick", 10, Run(10, 25, 5), Attack("R_K")),                         // staggers, reach 32.5
        Technique("Forward punch", 10, Close(), Attack("PF")),                           // block stun 15
        Technique("Low kick", 10, Close(), Attack("KD")),                                // Low
        Technique("Jump kick", 10, Position("JumpForward"), Attack("JF_K")),              // High
        Technique("Throw", 10, Close(0, 10, 4.5f), Throw("P_Front")),                    // range 12
        Technique("Suplex", 10, Close(0, 10, 4.5f), Throw("P_Behind")),
        Technique("Disarm", 10, Close(0, 10, 4.5f), Throw("P_FrontDisarm")),
        Technique("Punch", 10, Attack("P")),
        Technique("Back punch", 10, Close(0, 15, 5, "Back"), Attack("PB")),
        Technique("Getup", 10, Attack("GETUP_KF")),                                       // KONCOMgetup_kick_fw: reach 16.7
        Technique("Circle", 40, Circle(true, 0.8f, 120, 0)));

    private static CompiledTechnique T(string name) => Moves.Actions.Single(t => t.Name == name);

    private static float Weight(CompiledTechnique t, MeleeSituation s, MeleeMemory? m = null, CompiledTechnique? current = null) =>
        MeleeChooser.Weight(t, s, Moves.Profile, m ?? new MeleeMemory(), current);

    [Fact]
    public void Guard_multiplier_is_one_of_the_six_by_the_target_s_stance()
    {
        var guarding = At(guard: TargetGuard.Guarding);
        Assert.Equal(2f, MeleeChooser.Guard(T("Combo"), At(), Thug));
        Assert.Equal(1.5f, MeleeChooser.Guard(T("Kfw"), guarding, Thug));
        Assert.Equal(1.2f, MeleeChooser.Guard(T("Run kick"), guarding, Thug));
        Assert.Equal(0.7f, MeleeChooser.Guard(T("Forward punch"), guarding, Thug));
        Assert.Equal(0.5f, MeleeChooser.Guard(T("Combo"), guarding, Thug));
        Assert.Equal(1.5f, MeleeChooser.Guard(T("Throw"), guarding, Thug));   // throws cannot be blocked

        // The attack's height needs the other stance: a low kick on a standing guard, a jump kick on a crouching one.
        Assert.Equal(0.5f, MeleeChooser.Guard(T("Low kick"), guarding, Thug));
        Assert.Equal(0.7f, MeleeChooser.Guard(T("Low kick"), guarding, Ninja));
        Assert.Equal(0.5f, MeleeChooser.Guard(T("Low kick"), guarding with { TargetCrouched = true }, Ninja));   // blocked low: plain
        Assert.Equal(0.7f, MeleeChooser.Guard(T("Jump kick"), guarding with { TargetCrouched = true }, Ninja));
        Assert.Equal(0.7f, MeleeChooser.Guard(T("Combo"), At(guard: TargetGuard.MustChangeStance), Ninja));   // it would have to turn
        Assert.Equal(1f, MeleeChooser.Guard(T("Circle"), guarding, Thug));
    }

    [Fact]
    public void Directional_attacks_fade_between_45_and_60_degrees_and_generous_ones_between_70_and_110()
    {
        var punch = T("Punch");
        Assert.Equal(new[] { 1f, 1f, 0.5f, 0f, 0f }, new[] { 0f, 45, 52.5f, 60, -90 }.Select(b => MeleeChooser.Direction(punch, At(bearing: b))));
        var generous = Kit(Technique("Punch", 10, Attack("P")) with { Flags = MeleeTechniqueFlags.GenerousDirection }).Actions[0];
        Assert.Equal(new[] { 1f, 0.5f, 0f }, new[] { 70f, -90, 110 }.Select(b => MeleeChooser.Direction(generous, At(bearing: b))));
        var side = Kit(Technique("Left punch", 10, Attack("PL"))).Actions[0];   // its line points left of the facing
        Assert.Equal((1f, 0f), (MeleeChooser.Direction(side, At(bearing: 90)), MeleeChooser.Direction(side, At(bearing: 0))));

        // After a positioning move the AI turns: free up to a standing turn (90°), half for an about-turn.
        var back = T("Back punch");
        Assert.Equal(new[] { 0.5f, 0.75f, 1f, 1f }, new[] { 0f, 45, 90, 180 }.Select(b => MeleeChooser.Direction(back, At(bearing: b))));
        Assert.Equal(1f, MeleeChooser.Direction(T("Circle"), At(bearing: 120)));
    }

    [Fact]
    public void Throws_fade_to_zero_over_30_degrees_off_front_or_behind()
    {
        Assert.Equal(new[] { 1f, 1f, 0.5f, 0f, 0f }, new[] { 0f, 60, 75, 90, 150 }.Select(b => MeleeChooser.Direction(T("Throw"), At(behind: b))));
        Assert.Equal(new[] { 1f, 1f, 0.5f, 0f, 0f }, new[] { 180f, 120, 105, 90, 30 }.Select(b => MeleeChooser.Direction(T("Suplex"), At(behind: b))));
    }

    [Fact]
    public void Disarm_throws_only_against_a_drawn_gun_when_unarmed()
    {
        var disarm = T("Disarm");
        Assert.Equal(0f, Weight(disarm, At()));
        Assert.Equal(20f, Weight(disarm, At() with { TargetArmed = true }));
        Assert.Equal(0f, Weight(disarm, At() with { TargetArmed = true, SelfArmed = true }));
        Assert.Equal(20f, Weight(T("Throw"), At()));
        Assert.Equal(0f, Weight(T("Throw"), At() with { TargetThrowable = false }));
    }

    [Fact]
    public void Connect_is_one_inside_the_reach_fades_over_the_tolerance_and_is_zero_beyond()
    {
        // Combo: covers 13.8 + 3 = 16.8 and may run in 0–15 (tolerance 5).
        var combo = T("Combo");
        Assert.Equal(16.8f, combo.IdealRange, 4);
        Assert.Equal(new[] { 1f, 1f, 1f, 0.5f, 0f }, new[] { 2f, 10, 31.8f, 34.3f, 36.8f }.Select(d => MathF.Round(MeleeChooser.Connects(combo, At(d)), 3)));

        // No positioning: the target must already be in reach (25.4 + 3), tolerance 2.
        var kfw = T("Kfw");
        Assert.Equal(new[] { 1f, 0.5f, 0f }, new[] { 28.4f, 29.4f, 31f }.Select(d => MathF.Round(MeleeChooser.Connects(kfw, At(d)), 3)));

        // The running kick (32.5 + 3) needs a run-in of 10–25: too near at 35.5, half at 43, full at 50, none at 65.5.
        var run = T("Run kick");
        Assert.Equal(new[] { 0f, 0f, 0.5f, 1f, 0f }, new[] { 10f, 35.5f, 43, 50, 65.5f }.Select(d => MathF.Round(MeleeChooser.Connects(run, At(d)), 3)));

        // A throw covers its range (12) and may close 0–10 (tolerance 4.5).
        Assert.Equal(new[] { 1f, 1f, 0f }, new[] { 5f, 22, 26.5f }.Select(d => MathF.Round(MeleeChooser.Connects(T("Throw"), At(d)), 3)));
        Assert.Equal(1f, MeleeChooser.Connects(T("Circle"), At(500)));
    }

    [Fact]
    public void A_lying_target_is_reached_only_by_techniques_whose_first_blow_is_low()
    {
        // Task 11 (ruling "The connect test", measured), narrowed by the final review: a target on the floor connects
        // with no standing or high first blow and no throw; a technique whose first blow is Low (the low kick) is judged
        // as against a standing target, as the original's volume test lets low attacks reach a lying body [L];
        // techniques that neither hit nor throw keep 1.
        Assert.Equal(1f, MeleeChooser.Connects(T("Combo"), At(10)));
        Assert.Equal(0f, MeleeChooser.Connects(T("Combo"), At(10) with { TargetFallen = true }));
        Assert.Equal(0f, MeleeChooser.Connects(T("Jump kick"), At(10) with { TargetFallen = true }));
        Assert.Equal(0f, MeleeChooser.Connects(T("Throw"), At(10) with { TargetFallen = true }));
        Assert.True(T("Low kick").Has(TechniqueTraits.HitsLow));
        Assert.Equal(MeleeChooser.Connects(T("Low kick"), At(10)), MeleeChooser.Connects(T("Low kick"), At(10) with { TargetFallen = true }));
        Assert.True(MeleeChooser.Connects(T("Low kick"), At(10) with { TargetFallen = true }) > 0);
        Assert.Equal(1f, MeleeChooser.Connects(T("Circle"), At(10) with { TargetFallen = true }));
    }

    [Fact]
    public void A_closing_target_is_reached_sooner()
    {
        // Kfw becomes active at frame 11: a target coming in at 0.3 units a tick is 3.3 nearer by then.
        var kfw = T("Kfw");
        Assert.Equal(0f, MeleeChooser.Connects(kfw, At(31)));
        Assert.Equal(1f, MeleeChooser.Connects(kfw, At(31, closing: 0.3f)));
        Assert.Equal(0f, MeleeChooser.Connects(kfw, At(28, closing: -0.3f)));   // backing away: 31.3 by then
    }

    [Fact]
    public void Repeat_delay_skips_and_penalty_lowers_and_decays()
    {
        var kit = Kit(Technique("Combo", 80, Close(), Attack("P")) with { RepeatDelay = 240 });
        var combo = kit.Actions[0];
        var m = new MeleeMemory();
        float W(int tick) => MeleeChooser.Weight(combo, At(tick: tick), kit.Profile, m, null);

        Assert.Equal(160f, W(100));
        m.Used(combo, 100);
        Assert.Equal((340, 0.4f), (m.UsableAt(combo.Index), m.Penalty(combo.Index)));
        Assert.Equal(0f, W(339));
        Assert.Equal(96f, W(340), 3);   // × (1 − 0.4)
        m.Used(combo, 340);
        m.Used(combo, 580);
        Assert.Equal(0.8f, m.Penalty(combo.Index));   // capped
        m.Decay();
        Assert.Equal(0.48f, m.Penalty(combo.Index), 5);
        Assert.Equal(83.2f, W(820), 3);
        m.Clear();
        Assert.Equal((int.MinValue, 0f), (m.UsableAt(combo.Index), m.Penalty(combo.Index)));
    }

    [Fact]
    public void An_aborted_technique_is_shunned_for_60_ticks()
    {
        var combo = T("Combo");
        var m = new MeleeMemory();
        m.Aborted(combo, 100);

        Assert.Equal(0f, Weight(combo, At(tick: 159), m));
        Assert.Equal(160f, Weight(combo, At(tick: 160), m));
        Assert.Equal(0f, m.Penalty(combo.Index));
    }

    [Fact]
    public void Without_a_token_damaging_techniques_weigh_zero()
    {
        var none = At(hasToken: false);
        Assert.All(new[] { "Combo", "Kfw", "Throw", "Punch" }, n => Assert.Equal(0f, Weight(T(n), none)));
        Assert.Equal(40f, Weight(T("Circle"), none with { Around = 60 }));   // the middle of its 0°–120° band
    }

    [Fact]
    public void From_the_fallen_state_only_get_up_techniques_count()
    {
        var lying = At(fallen: true);
        Assert.Equal(20f, Weight(T("Getup"), lying));   // 16.7 + 3 covers 10 units
        Assert.Equal(0f, Weight(T("Combo"), lying));
        Assert.Equal(0f, Weight(T("Circle"), lying));
        Assert.Equal(0f, Weight(T("Getup"), At()));
        Assert.Equal(0f, Weight(T("Getup"), At(25, fallen: true)));
    }

    [Fact]
    public void Pick_frequencies_follow_the_weights_over_many_seeds()
    {
        var kit = Kit(Technique("A", 80, Pause(0.5f)), Technique("B", 60, Pause(0.5f)), Technique("C", 30, Pause(0.5f)));
        const int n = 10_000;
        var counts = new int[3];
        for (int seed = 0; seed < n; seed++)
            counts[MeleeChooser.Pick(kit.Actions, At(), kit.Profile, new MeleeMemory(), null, new Random(seed))!.Index]++;

        foreach (var (count, weight) in counts.Zip(new[] { 80f, 60, 30 }))
        {
            double p = weight / 170, sigma = Math.Sqrt(p * (1 - p) / n);
            Assert.InRange((double)count / n, p - 4 * sigma, p + 4 * sigma);
        }
    }

    /// <summary>A random source whose draws are given.</summary>
    private sealed class Draws(params double[] values) : Random
    {
        private int _next;
        public int Used => _next;
        public override double NextDouble() => values[_next++];
    }

    [Fact]
    public void Equal_weights_break_ties_by_order_and_the_pick_is_seed_deterministic()
    {
        var kit = Kit(Technique("A", 50, Pause(0.5f)), Technique("Zero", 50, Close(), Attack("P")), Technique("B", 50, Pause(0.5f)));
        var s = At(hasToken: false);   // "Zero" weighs 0 and takes no share
        MeleeTechnique? Pick(Random r) => MeleeChooser.Pick(kit.Actions, s, kit.Profile, new MeleeMemory(), null, r)?.Source;

        Assert.Equal("A", Pick(new Draws(0.25))!.Name);
        Assert.Equal("A", Pick(new Draws(0.4999))!.Name);
        Assert.Equal("B", Pick(new Draws(0.5))!.Name);
        var picks = Enumerable.Range(0, 50).Select(seed => Pick(new Random(seed))!.Name).ToList();
        Assert.Equal(picks, Enumerable.Range(0, 50).Select(seed => Pick(new Random(seed))!.Name));
        Assert.Contains("A", picks);
        Assert.Contains("B", picks);

        // Nothing viable: null, and no draw is made.
        var none = new Draws();
        Assert.Null(MeleeChooser.Pick(new[] { kit.Actions[1] }, s, kit.Profile, new MeleeMemory(), null, none));
        Assert.Equal(0, none.Used);

        // The current technique counts double while it is interruptible.
        var combo = T("Combo");
        var interruptible = Kit(combo.Source with { Flags = MeleeTechniqueFlags.Interruptible }).Actions[0];
        Assert.Equal(160f, Weight(combo, At(), current: combo));
        Assert.Equal(320f, MeleeChooser.Weight(interruptible, At(), Moves.Profile, new MeleeMemory(), interruptible));
    }

    [Fact]
    public void The_situation_is_read_from_the_fighters()
    {
        // Konoko at the origin facing +Z; the other 12 units ahead facing her, in its plain idle out of combat: open.
        var (d, a, b) = CombatDriver.Duel(12);
        var s = MeleeSituation.Of(a, b, hasToken: true, tick: 7);
        Assert.Equal((12f, 0f, 0f, TargetGuard.Open), (s.Distance, s.Bearing, s.BehindAngle, s.Guard));
        Assert.Equal((false, false, false, true, true, false, 7), (s.TargetCrouched, s.TargetArmed, s.SelfArmed, s.TargetThrowable, s.HasToken, s.Fallen, s.Tick));
        Assert.Equal(0f, s.Around, 3);

        // Locked on her it stands in its combat idle (BlockHigh): guarding; turned 30° away it would have to turn first.
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero), Target: a));
        d.Run(60);
        Assert.Equal(TargetGuard.Guarding, MeleeSituation.Of(a, b, true, 0).Guard);
        b.Controller.SetFacing(MathF.PI + 30 * MathF.PI / 180);   // still in the idle, now 30° off: outside the 20° block angle
        Assert.Equal(TargetGuard.MustChangeStance, MeleeSituation.Of(a, b, true, 0).Guard);

        // To the left (+X when facing +Z): bearing +90; seen from behind the target: 180.
        b.Controller.Teleport(new Vector3(12, 0, 0));
        b.Controller.SetFacing(MathF.PI / 2);
        var side = MeleeSituation.Of(a, b, true, 0);
        Assert.Equal(90f, side.Bearing, 3);
        Assert.Equal(180f, side.BehindAngle, 3);
        Assert.Equal(180f, MathF.Abs(side.Around), 3);

        // Turned to face +Z it has her on its right (its left is +X): + (the original's sign); facing −Z, on its left: −.
        b.Controller.SetFacing(0);
        Assert.Equal(90f, MeleeSituation.Of(a, b, true, 0).Around, 3);
        b.Controller.SetFacing(MathF.PI);
        Assert.Equal(-90f, MeleeSituation.Of(a, b, true, 0).Around, 3);
    }

    [Fact]
    public void Maneuvers_weigh_by_their_ranges_and_circle_angles()
    {
        var kit = Kit(
            Technique("Back off", 10, Retreat(1, 20, 10)),
            Technique("Come on", 10, Advance(1, 15, 10)),
            Technique("Circle", 10, Circle(true, 0.8f, 120, 0)),
            Technique("Maybe", 10, Pause(0.2f), RandomStop(50), Retreat(1, 20, 10)));
        float F(string name, MeleeSituation s) => MeleeChooser.Maneuvers(kit.Actions.Single(t => t.Name == name), s);

        // Retreat (max range 20, threshold 10): full within 20, fading to 0 at 30.
        Assert.Equal(1f, F("Back off", At(distance: 15)));
        Assert.Equal(0.5f, F("Back off", At(distance: 25)), 3);
        Assert.Equal(0f, F("Back off", At(distance: 31)));
        // Advance (min range 15, threshold 10): 0 within 25, full from 35.
        Assert.Equal(0f, F("Come on", At(distance: 24)));
        Assert.Equal(0.5f, F("Come on", At(distance: 30)), 3);
        Assert.Equal(1f, F("Come on", At(distance: 40)));
        // A circle between 0° and 120° (either order) round to the target's right, fading over 10° from either edge.
        Assert.Equal(0f, F("Circle", At() with { Around = -5 }));
        Assert.Equal(0.5f, F("Circle", At() with { Around = 5 }), 3);
        Assert.Equal(1f, F("Circle", At() with { Around = 60 }));
        Assert.Equal(0.5f, F("Circle", At() with { Around = 115 }), 3);
        Assert.Equal(0f, F("Circle", At() with { Around = 130 }));
        // Moves after a RandomStop are not weighed; the factor joins the weight.
        Assert.Equal(1f, F("Maybe", At(distance: 40)));
        Assert.Equal(0f, MeleeChooser.Weight(kit.Actions[0], At(distance: 31), kit.Profile, new MeleeMemory(), null));
        Assert.Equal(5f, MeleeChooser.Weight(kit.Actions[0], At(distance: 25), kit.Profile, new MeleeMemory(), null), 3);
    }
}
