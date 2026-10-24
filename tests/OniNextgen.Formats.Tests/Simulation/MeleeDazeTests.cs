using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.MeleeSamples;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Knockdown, daze and getting up (ai.md §4.2 "Down and up", combat.md §4.2): <see cref="MeleeAi"/> on Konoko's synthetic set.</summary>
public class MeleeDazeTests
{
    /// <summary>Konoko's set with the class's dazed time 60–100 ticks (the profile's own 60–100 is not used).</summary>
    private static readonly FighterSetup Dazed = CombatDriver.Konoko with { Name = "dazed", Stats = CombatStats.Konoko with { DazedMin = 60, DazedMax = 100 } };

    /// <summary>
    /// Konoko standing at the origin facing +Z (no input) and a melee AI of <paramref name="setup"/> (default
    /// <see cref="Dazed"/>) <paramref name="distance"/> ahead facing her with <paramref name="profile"/> (null: no profile).
    /// </summary>
    private static (CombatDriver D, Fighter Her, Fighter Ai, MeleeAi Melee) Fight(MeleeProfile? profile, int seed = 1, float distance = 10,
        FighterSetup? setup = null)
    {
        var d = new CombatDriver();
        var her = d.Add(Vector3.Zero, 0);
        setup ??= Dazed;
        var kit = profile is null ? null : MeleeKit.Compile(profile, setup.Moves);
        var melee = new MeleeAi(kit, MeleeSettings.Normal, new Random(seed));
        var ai = d.World.Spawn(setup, new Vector3(0, 0, distance), MathF.PI, new DelegateBrain((w, self) => melee.Think(w, self, her)), Teams.Syndicate);
        return (d, her, ai, melee);
    }

    /// <summary>A profile with only the given actions, no reactions, and the profile's own dazed time 10–20 (never used).</summary>
    private static MeleeProfile Only(params MeleeTechnique[] actions) => Profile(actions) with { DazedMin = 10, DazedMax = 20 };

    /// <summary>Knocks the AI down and runs until it lies dazed; the tick it started lying (its daze starts the tick after).</summary>
    private static int KnockDown(CombatDriver d, Fighter ai, MeleeAi melee)
    {
        ai.Controller.TryStart(T.KnockdownHead, force: true);
        d.RunUntil(() => melee.DazedUntil >= 0, 120);
        return d.World.Tick;
    }

    /// <summary>The animation types the fighter starts within <paramref name="ticks"/>, but the lying idle's loops (Stand).</summary>
    private static List<T> Started(CombatDriver d, Fighter f, int ticks, Action? afterEach = null)
    {
        var started = new List<T>();
        int transitions = f.Controller.Transitions;
        d.Run(ticks, _ =>
        {
            if (f.Controller.Transitions != transitions && f.Controller.Animation.Type != T.Stand) started.Add(f.Controller.Animation.Type);
            transitions = f.Controller.Transitions;
            afterEach?.Invoke();
        });
        return started;
    }

    [Fact]
    public void Dazed_time_is_uniform_in_the_class_range_over_many_seeds()
    {
        Assert.Equal((60, 100), MeleeAi.DazedRange(Dazed.Stats));
        const int Seeds = 300;
        var lengths = new List<int>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            var (d, _, ai, melee) = Fight(Only(Technique("Wait", 10, Pause(1))), seed);
            int at = KnockDown(d, ai, melee);
            lengths.Add(melee.DazedUntil - at);
            Assert.Equal("dazed", melee.Activity);
        }
        // Uniform over 60..99 (the original's [min, max) draw [L]): mean 79.5, variance (40² − 1) / 12.
        Assert.InRange(lengths.Min(), 60, 62);
        Assert.InRange(lengths.Max(), 97, 99);
        double sigma = Math.Sqrt((40.0 * 40 - 1) / 12 / Seeds);
        Assert.InRange(lengths.Average(), 79.5 - 4 * sigma, 79.5 + 4 * sigma);
    }

    [Fact]
    public void A_hit_while_dazed_ends_the_daze_at_once()
    {
        // Lying dazed; she steps up to 8 units and sweeps it (KONCOMkick_low1: Low, reach 13.7).
        var (d, her, ai, melee) = Fight(Only(Technique("Wait", 10, Pause(1))));
        int at = KnockDown(d, ai, melee);
        int until = melee.DazedUntil;
        her.Controller.Teleport(ai.Position - new Vector3(0, 0, 8));
        her.Controller.TryStart(T.KickLow, force: true);
        int hit = -1, up = -1;
        d.Run(120, w =>
        {
            if (hit < 0 && w.Hits.Any(h => h.Victim == ai && h.Damage > 0)) hit = w.Tick;
            if (up < 0 && ai.Controller.Animation.Type == T.Run) up = w.Tick;
        });
        Assert.True(hit > at, "the sweep should land on it");
        Assert.True(up > 0 && up < until, $"got up at {up}, its daze ran until {until}");
        Assert.True(up - hit <= 45, $"hit at {hit}, up at {up}");   // its HitFallen (40 frames), then up at once
    }

    [Fact]
    public void Get_up_uses_a_fallen_state_technique_by_weight()
    {
        // The get-up kick (GETUP_KF: KONCOMgetup_kick_fw, reach 16.7) with her 12 units ahead of where it lies (the
        // knockdown carried it 13.5 units back).
        var (d, her, ai, melee) = Fight(Only(Technique("Getup Kick Fwd", 10, Attack("GETUP_KF")), Technique("Wait", 10, Pause(1))));
        KnockDown(d, ai, melee);
        her.Controller.Teleport(ai.Position - new Vector3(0, 0, 12));
        var started = Started(d, ai, 150);
        Assert.Contains(T.Kick, started);
        Assert.DoesNotContain(T.Run, started);

        // Between the get-up kick (80) and the backward get-up (20), both are used over seeds, the kick more often.
        int kicks = 0, backs = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            (d, her, ai, melee) = Fight(Only(Technique("Getup Kick Fwd", 80, Attack("GETUP_KF")), Technique("Getup Back", 20,
                Move(MeleeMoveKind.Maneuver, "GetUpBackward"))), seed);
            KnockDown(d, ai, melee);
            her.Controller.Teleport(ai.Position - new Vector3(0, 0, 12));
            var types = Started(d, ai, 150);
            if (types.Contains(T.Kick)) kicks++;
            if (types.Contains(T.RunBackwards)) backs++;
        }
        Assert.Equal(60, kicks + backs);
        Assert.True(kicks > backs && backs > 0, $"{kicks} kicks, {backs} backward");
    }

    [Fact]
    public void Without_a_get_up_technique_it_gets_up_forwards()
    {
        var (d, _, ai, melee) = Fight(Only(Technique("Wait", 10, Pause(1))));
        KnockDown(d, ai, melee);
        var activities = new HashSet<string>();
        var started = Started(d, ai, 150, () => activities.Add(melee.Activity));
        Assert.Equal(T.Run, started.First());   // KONCOMgetup_fw
        Assert.Contains("getting up", activities);
    }

    [Fact]
    public void A_profileless_ai_gets_up_the_r_getup_way()
    {
        // No profile: the class's daze, then R-Getup's order (Run first; a class without the movement get-ups kicks).
        var (d, _, ai, melee) = Fight(null);
        int at = KnockDown(d, ai, melee);
        Assert.InRange(melee.DazedUntil - at, 60, 99);
        Assert.Equal(T.Run, Started(d, ai, 150).First());

        var kicker = Dazed with
        {
            Name = "kicker",
            Moves = new MovementSet(Dazed.Moves.Animations.Where(a =>
                !(a.FromState == AnimationState.FallenBack && !a.IsAttack && a.Type != T.HitFallen && a.Type != T.Stand))),
        };
        (d, _, ai, melee) = Fight(null, setup: kicker);
        KnockDown(d, ai, melee);
        var activities = new HashSet<string>();
        var started = Started(d, ai, 150, () => activities.Add(melee.Activity));
        Assert.Equal(T.Kick, started.First());
        Assert.Contains("getting up", activities);
    }

    [Fact]
    public void The_technique_in_progress_is_dropped_on_a_knockdown_or_throw()
    {
        var (d, her, ai, melee) = Fight(Only(Technique("Wait", 10, Pause(5))));
        d.Run(5);
        Assert.Equal("Wait", melee.Current?.Name);
        ai.Controller.TryStart(T.KnockdownHead, force: true);
        d.Run(2);
        Assert.Null(melee.Current);
        Assert.Equal("down", melee.Activity);
        Assert.Equal(-1, melee.DazedUntil);   // not lying yet

        // Thrown (her forward punch throw, range 12): dropped too, and not shunned.
        (d, her, ai, melee) = Fight(Only(Technique("Wait", 10, Pause(5))), distance: 10);
        d.Run(5);
        Assert.True(Throws.TryThrow(her, kick: false, running: false));
        d.Run(1);
        Assert.Null(melee.Current);
        Assert.True(melee.Memory.UsableAt(0) <= d.World.Tick);
    }
}
