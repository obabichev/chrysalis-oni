using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The AIs of levels 1 and 2 with their real data on a flat floor (both sets).</summary>
public class AiRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_ais_get_profiles_without_warnings()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
                var ais = world.Ai.Ais.ToList();
                Assert.Equal(number == 1 ? 57 : 38, ais.Count);
                foreach (var (c, brain) in ais)
                {
                    var profile = brain.Ai.Profile;
                    var p = c.Placement!;
                    Assert.Equal(p.CombatId, profile.Combat.Id == -1 ? -1 : profile.Combat.Id);
                    Assert.Equal((p.InitialAlert, p.MinimumAlert, p.InvestigateAlert, p.LostContact),
                        (profile.InitialAlert, profile.MinimumAlert, profile.InvestigateAlert, profile.Lost));
                    Assert.Same(c.Fighter.Setup.Ai, profile.Class);
                    Assert.Equal(unchecked(number * 1_000_003 + (int)p.Id), profile.Seed);
                    Assert.Equal((AiState.Job, profile.InitialAlert), (brain.State, brain.Ai.Alert.Level));
                }
                Assert.DoesNotContain(world.Log.Diagnostics, d => d.Message.Contains("combat profile"));
                output.WriteLine($"{set} level {number}: {ais.Count} AIs; combat ids " +
                                 string.Join(", ", ais.GroupBy(a => a.Brain.Ai.Profile.Combat.Id).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}")));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_runs_600_ticks_of_scripts_with_ais_and_no_errors()
    {
        // From the save points whose first 600 ticks have AIs (the training's start has none): 2, 1, 2 and 4 of them; at
        // save point 2 the office thug A_t48 sees Konoko and fights her.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            foreach (var (savePoint, count) in new[] { (1, 2), (2, 1), (3, 2), (5, 4) })
            {
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true, SavePoint = savePoint });
                world.Start();
                for (int i = 0; i < 600; i++) world.Step();
                var ais = world.Ai.Ais.ToList();
                output.WriteLine($"{set} save point {savePoint}: " +
                                 string.Join("; ", ais.Select(a => $"{a.Character.Name} {a.Brain.State} {a.Brain.Ai.Alert.Level} clock {a.Brain.Ai.Clock} '{a.Brain.Activity}'")));
                Assert.Equal(0, world.Log.Errors);
                Assert.Equal(count, ais.Count);
                // Kerr and Griffin stand passive at save point 1: their clocks are frozen (ruling "Passivity").
                Assert.All(ais, a => Assert.Equal(a.Brain.Activity == "passive" ? 0 : 600, a.Brain.Ai.Clock));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_startle_animations_exist_for_every_direction()
    {
        // R-Startle: the four startle types from standing, for the level 1 guards; and (R-Panic) the panic idles a
        // non-combatant plays, now that the panic varient is loaded (the civilians, thugs and Konoko have them; the
        // strikers have none).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            foreach (string name in new[] { "striker_easy_1", "thug_wh_1" })
            {
                var moves = level.Setups[name].Moves;
                foreach (var type in new[] { AnimationType.StartleFw, AnimationType.StartleLt, AnimationType.StartleBk, AnimationType.StartleRt })
                    Assert.NotEmpty(moves.Candidates(AnimationState.Standing, type, AnimationVarient.None));
            }
            foreach (string name in new[] { "generic_male_2", "thug_wh_1", "konoko_generic" })
            {
                var idles = level.Setups[name].Moves.Candidates(AnimationState.Standing, AnimationType.Stand, AnimationVarient.Panic);
                Assert.NotEmpty(idles);
                Assert.All(idles, c => Assert.True((c.Animation.Varient & AnimationVarient.Panic) != 0, $"{set} {name} {c.Animation.Name}"));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_callout_lines_resolve_in_the_sound_library()
    {
        // R-Callouts: every vocalisation line of every class level 1 loads is a dialogue-capable ambient of its library.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var lines = level.Setups.Values.SelectMany(s => Enum.GetValues<AiVocalisation>().Select(v => s.Ai.Vocalisations.Line(v)))
                .Where(l => l.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            output.WriteLine($"{set}: {level.Setups.Count} classes, {lines.Count} distinct lines");
            Assert.Equal(18, level.Setups.Count);
            Assert.InRange(lines.Count, 10, 60);
            Assert.All(lines, l => Assert.NotNull(level.Sounds.Ambient(l)));
        }
    }
}
