using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.MeleeSamples;

namespace OniNextgen.Formats.Tests.Simulation;

public class DuelCheckTests
{
    [Fact]
    public void A_fight_on_open_ground_where_both_get_hurt_passes()
    {
        var (d, k, p) = CombatDriver.Duel(30);
        p.Brain = new SparringBrain(new SparringSettings { Aggression = 1, Seed = 5 });
        d.Scripts[k.Id] = t => new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: t % 90 == 60), Punch: t % 90 is 0 or 10 or 30,
            Kick: t % 90 == 60, Target: p);
        var check = new DuelCheck(k, p);
        d.Run(1200, w => check.Record(w, w.Level));
        Assert.Empty(check.Failures(fps: 120));
        Assert.True(check.Hits > 0);
        Assert.StartsWith("ok · 1200 ticks", check.Summary(120));
    }

    /// <summary>MELE 39's numbers with three techniques Konoko's synthetic set can perform.</summary>
    private static readonly MeleeProfile Three = Profile(
        Technique("Punch_Cmbo", 80, Close(), Attack("P"), Attack("PP"), Attack("PPP"), Pause(0.7f)),
        Technique("Kick", 60, Close(), Attack("K"), Pause(0.5f)),
        Technique("Kick_Fwd", 30, Close(), Attack("KF"), Pause(0.5f)));

    /// <summary>
    /// Konoko and an AI partner (a <see cref="MeleeBrain"/> with <paramref name="profile"/>) 20 units apart; she punches
    /// twice every <paramref name="every"/> ticks at it (0: never). Returns the driver, Konoko, the partner and its brain.
    /// </summary>
    private static (CombatDriver D, Fighter K, Fighter P, MeleeBrain Brain) AiDuel(MeleeProfile profile, int every)
    {
        var (d, k, p) = CombatDriver.Duel(20);
        var brain = new MeleeBrain(MeleeKit.Compile(profile, CombatDriver.Konoko.Moves), 3, MeleeSettings.Normal);
        p.Brain = brain;
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: every > 0 && t % every is 0 or 10, Target: p);
        return (d, k, p, brain);
    }

    [Fact]
    public void An_ai_partner_s_techniques_are_counted_and_must_come_from_its_profile()
    {
        // 5b-3 Task 10 (ruling "Duel check"): the duel line of an AI partner counts the techniques it started (each start,
        // its distinct names) and its block and dodge reactions; techniques not of the profile the level gives its class
        // count as foreign and fail the duel.
        var (d, k, p, brain) = AiDuel(Three, 60);
        Assert.Equal(0, brain.Melee.Kit!.Dropped);
        var check = new DuelCheck(k, p) { Profile = Three };
        var other = new DuelCheck(k, p) { Profile = Profile(Technique("Punch_Cmbo", 80, Close(), Attack("P"))) };   // equal names, another profile
        d.Run(1800, w =>
        {
            check.Record(w, w.Level);
            other.Record(w, w.Level);
        });
        Assert.Equal(3, check.DistinctTechniques);
        Assert.True(check.TechniquesStarted >= 6, $"{check.TechniquesStarted} started");
        Assert.Equal(0, check.Foreign);
        Assert.Equal(brain.Melee.Blocks, check.PartnerBlocks);
        Assert.True(check.PartnerBlocks > 0, "blocked her punches");
        Assert.Equal(brain.Melee.Dodges, check.PartnerDodges);
        Assert.Empty(check.Failures(fps: 120));
        Assert.Contains($" · techniques {check.TechniquesStarted} (3 distinct) · blocks {check.PartnerBlocks} · dodges {check.PartnerDodges}",
            check.Summary(120));
        Assert.Equal(other.TechniquesStarted, other.Foreign);
        Assert.Contains("technique outside the profile", other.Failures(fps: 120));
    }

    [Fact]
    public void Fewer_than_three_distinct_techniques_or_no_reaction_fails()
    {
        // She never attacks (her combat stance blocks its punches, so neither is hurt): the partner has nothing to block or
        // dodge, and its profile has one technique.
        var (d, k, p, _) = AiDuel(Profile(Technique("Punch_Cmbo", 80, Close(), Attack("P"), Attack("PP"), Pause(0.7f))), 0);
        var check = new DuelCheck(k, p);
        d.Run(900, w => check.Record(w, w.Level));
        Assert.Equal(1, check.DistinctTechniques);
        Assert.Equal(new[] { "konoko lost no health", "konoko lost no health", "fewer than 3 distinct techniques", "no block or dodge" }, check.Failures(fps: 120));
    }

    [Fact]
    public void The_sparring_lines_are_unchanged()
    {
        // The 12 sparring duel lines keep their summary and pass rules: no technique counts, no technique failures.
        var (d, k, p) = CombatDriver.Duel(30);
        p.Brain = new SparringBrain(new SparringSettings { Aggression = 1, Seed = 5 });
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: t % 90 is 0 or 10 or 30, Target: p);
        var check = new DuelCheck(k, p);
        d.Run(1200, w => check.Record(w, w.Level));
        Assert.Equal(0, check.TechniquesStarted);
        Assert.Empty(check.Failures(fps: 120));
        Assert.DoesNotContain("techniques", check.Summary(120));
        Assert.EndsWith(" · fps 120", check.Summary(120));
    }

    [Fact]
    public void A_duel_where_one_side_is_never_hurt_or_the_frame_rate_is_low_fails()
    {
        var (d, k, p) = CombatDriver.Duel(60);
        var check = new DuelCheck(k, p);
        d.Run(60, w => check.Record(w, w.Level));
        Assert.Equal(new[] { "konoko lost no health", "konoko lost no health", "40 FPS" }, check.Failures(fps: 40));
        Assert.StartsWith("FAILED (", check.Summary(40));
    }

    [Fact]
    public void Fighters_inside_the_level_or_inside_each_other_are_counted()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-5, 0, 18), new Vector3(5, 30, 22));   // a pillar around b
        var d = new CombatDriver(level);
        var a = d.Add(Vector3.Zero, 0);
        var b = d.Add(new Vector3(0, 0, 20), MathF.PI, team: Teams.Syndicate, floorSearch: null);
        var check = new DuelCheck(a, b);
        check.Record(d.World, level);
        Assert.Equal(1, check.InsideTicks);
        Assert.Equal(0, check.OverlapTicks);
        var c = d.Add(new Vector3(1, 0, 0), 0, team: Teams.Syndicate, floorSearch: null);                          // standing inside a
        check.Record(d.World, level);
        Assert.Equal(1, check.OverlapTicks);
        Assert.Equal(2, check.Ticks);
    }
}
