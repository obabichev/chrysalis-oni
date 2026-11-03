using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-Startle and the alert lines (ai.md §2.3, ruling "Startle and glances"): the startle animation by bearing, when an
/// AI does not startle, the startle and alert lines, the quick looks while startled. The guard faces +Z at the origin.
/// </summary>
public class AiStartleTests
{
    /// <summary>striker_easy_1's AI with every line at chance 100 (lines named after their vocalisation).</summary>
    internal static readonly OnccAi Talker = OnccAi.Default with
    {
        Vocalisations = new OnccVocalisations(Enumerable.Repeat(100, 10).ToArray(),
            Enum.GetValues<AiVocalisation>().Select(v => v.ToString().ToLowerInvariant()).ToArray()),
    };

    /// <summary>A brain of <paramref name="ai"/> whose said lines (with its clock) go to the returned list.</summary>
    internal static (AiBrain Brain, Fighter Guard, Fighter Konoko, List<string> Said) Speaker(OnccAi? ai = null,
        CharacterAlert alert = CharacterAlert.Low, bool nonCombatant = false, CombatProfile? combat = null)
    {
        var profile = Profile(alert, nonCombatant: nonCombatant, ai: ai ?? Talker);
        if (combat is not null) profile = profile with { Combat = combat };
        var (brain, guard, konoko, _) = Setup(profile);
        var said = new List<string>();
        brain.Speak = line => said.Add($"{line} {brain.Clock}");
        return (brain, guard, konoko, said);
    }

    [Fact]
    public void A_rise_from_low_to_combat_startles_toward_the_contact()
    {
        // [L]: the contact's bearing from the facing plus 45°, in quarters: forward, left (+X here), back, right.
        foreach (var (at, expected) in new[]
        {
            (new Vector3(0, 0, 100), T.StartleFw), (new Vector3(100, 0, 0), T.StartleLt),
            (new Vector3(0, 0, -100), T.StartleBk), (new Vector3(-100, 0, 0), T.StartleRt),
        })
        {
            var (brain, guard, konoko, said) = Speaker();
            konoko.Controller.Teleport(at);
            brain.Think(guard, false, false);
            brain.See(konoko, Sighting.Sight, true);
            var d = brain.Think(guard, false, false);
            Assert.Equal((AiState.Combat, (T?)expected), (d.State, d.Play));
            Assert.Null(brain.Think(guard, false, false).Play);   // once
            Assert.Equal(new[] { "startle 0" }, said);
        }
        Assert.Equal(T.StartleFw, AiBrain.StartleFor(MathF.PI / 4 - 0.01f));
        Assert.Equal(T.StartleLt, AiBrain.StartleFor(MathF.PI / 4 + 0.01f));
        Assert.Equal(T.StartleBk, AiBrain.StartleFor(-MathF.PI + 0.1f));
        Assert.Equal(T.StartleRt, AiBrain.StartleFor(-MathF.PI / 4 - 0.01f));
    }

    [Fact]
    public void No_startle_for_no_startle_classes_known_characters_or_after_60_ticks()
    {
        // A class that never startles: no animation, but the startle line on the rise to combat [L].
        var (never, guard, konoko, said) = Speaker(Talker with { Flags = OnccAiFlags.NoStartleAnim });
        never.See(konoko, Sighting.Sight, true);
        Assert.Null(never.Think(guard, false, false).Play);
        Assert.Equal(new[] { "startle 0" }, said);

        // A character it had seen for certain before: no second startle.
        var (known, guard2, konoko2, _) = Speaker();
        known.See(konoko2, Sighting.Sight, true);
        Assert.NotNull(known.Think(guard2, false, false).Play);
        Run(known, guard2, AiBrain.StartledTicks + 1);
        known.Alert.Set(CharacterAlert.Low, known.Clock);   // back below medium: the 60-tick window opens again
        known.See(konoko2, Sighting.Sight, true);
        Assert.Equal((AiState.Combat, (T?)null), (known.State, known.Think(guard2, false, false).Play));

        // First alerted (a danger noise: medium) 61 ticks before the sight: too late to startle; 30 ticks: in time.
        foreach (var (gap, startles) in new[] { (61, false), (30, true) })
        {
            var (late, guard3, konoko3, _) = Speaker();
            late.Hear(Heard(AiSoundType.Danger, konoko3), true);
            Assert.Null(late.Think(guard3, false, false).Play);   // medium alert: no startle
            Run(late, guard3, gap);
            late.See(konoko3, Sighting.Sight, true);
            Assert.Equal(startles, late.Think(guard3, false, false).Play is not null);
        }
    }

    [Fact]
    public void A_class_without_the_animation_says_the_startle_line_only_when_it_goes_to_combat()
    {
        // [L]: an animation it cannot play is no startle; the startle line then comes only with combat, else the alert line.
        var (high, guard, konoko, said) = Speaker();
        high.CanPlay = _ => false;
        high.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Null(high.Think(guard, false, false).Play);
        Assert.False(high.Startled);
        Run(high, guard, AiBrain.AlertLineMax);
        Assert.Single(said);
        Assert.StartsWith("alert ", said[0]);

        var (combat, guard2, konoko2, said2) = Speaker();
        combat.CanPlay = _ => false;
        combat.See(konoko2, Sighting.Sight, true);
        Assert.Null(combat.Think(guard2, false, false).Play);
        Assert.Equal(new[] { "startle 0" }, said2);
    }

    [Fact]
    public void A_rise_without_startle_says_the_alert_line_60_to_90_ticks_later_unless_fully_alerted()
    {
        var delays = new List<int>();
        foreach (int seed in Enumerable.Range(0, 8))
        {
            var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull, ai: Talker) with { Seed = seed });
            var said = new List<string>();
            brain.Speak = line => said.Add($"{line} {brain.Clock}");
            brain.Hear(Heard(AiSoundType.Interesting, konoko), true);   // lull → low: no startle
            Run(brain, guard, AiBrain.AlertLineMax);
            delays.Add(int.Parse(Assert.Single(said)["alert ".Length..]));
            Run(brain, guard, 300);
            brain.See(konoko, Sighting.Sight, true);   // low → combat later: once per life, no second line
            Assert.Single(said);
        }
        Assert.All(delays, d => Assert.InRange(d, AiBrain.AlertLineMin, AiBrain.AlertLineMax - 1));
        Assert.True(delays.Distinct().Count() > 1);

        // Fully alerted before the alert line is due: the startle line instead, and no alert line afterwards.
        var (rushed, guard2, konoko2, said2) = Speaker(alert: CharacterAlert.Lull);
        rushed.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        Run(rushed, guard2, 10);
        rushed.See(konoko2, Sighting.Sight, true);
        Run(rushed, guard2, 200);
        Assert.Equal(new[] { "startle 10" }, said2);
    }

    [Fact]
    public void Startled_ais_look_every_4_ticks_until_fighting()
    {
        // A gunshot from behind startles a low guard (high alert) and it runs there; startled, it looks every 4 ticks.
        var (brain, guard, konoko, _) = Speaker();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((T?)T.StartleBk, brain.Think(guard, false, false).Play);
        Assert.True(brain.Startled);
        var looks = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            brain.Tick();
            if (brain.WantsLook(index: 3)) looks.Add(brain.Clock);
            brain.Think(guard, false, false);
        }
        Assert.Equal(15, looks.Count);
        Assert.All(looks.Zip(looks.Skip(1)), p => Assert.Equal(AiVision.StartledPeriod, p.Second - p.First));
        brain.See(konoko, Sighting.Sight, true);   // fighting: no longer startled
        Assert.False(brain.Startled);
        looks.Clear();
        for (int i = 0; i < 20; i++)
        {
            brain.Tick();
            if (brain.WantsLook(index: 3)) looks.Add(brain.Clock);
        }
        Assert.Equal(4, looks.Count);   // the combat check: every 5 ticks
        Run(brain, guard, AiBrain.StartledTicks);
        Assert.False(brain.Startled);
    }

    [Fact]
    public void A_hit_during_the_startle_animation_fights_after_it_without_a_second_startle()
    {
        // Review Focus 1: a gunshot startles it; a melee hit 10 ticks later (still within the 60-tick window) makes it
        // fight the attacker without a second startle (the original could startle again: fixed) and says no second line.
        var (brain, guard, konoko, said) = Speaker();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.NotNull(brain.Think(guard, false, false).Play);
        Run(brain, guard, 10);
        brain.Hurt(konoko, melee: true);
        var d = brain.Think(guard, false, false);
        Assert.Equal((AiState.Combat, (T?)null), (d.State, d.Play));
        Assert.Same(konoko, d.Fight);
        Assert.Equal(new[] { "startle 0" }, said);
    }

    [Fact]
    public void A_startle_into_combat_makes_the_first_shot_wild_and_a_forced_target_does_not()
    {
        var (brain, guard, konoko, _) = AiBrainTests.Setup(AiBrainTests.Profile(CharacterAlert.Low));
        brain.CanPlay = _ => true;
        brain.Body = guard;
        brain.Tick();
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.True(brain.WildShotDue);
        var (forced, _, her, _) = AiBrainTests.Setup(AiBrainTests.Profile(CharacterAlert.Low));
        forced.CanPlay = _ => true;
        forced.Tick();
        forced.Force(her);
        Assert.False(forced.WildShotDue);
    }
}
