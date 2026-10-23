using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The class and placement AI data of levels 1–4 against the survey (ai.md §1.1, §1.2, §8), both data sets.</summary>
public class AiDataRealDataTests
{
    private static OnccAi ClassAi(GameData data, int level, string name)
    {
        using var files = data.OpenLevel(level);
        return Oncc.ReadAi(CharacterLoader.Find(files, name)!.Value);
    }

    private static float Degrees(float cosine) => MathF.Round(MathF.Acos(cosine) * 180 / MathF.PI, 1);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_easy_1_ai_values()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ai = ClassAi(data, 1, "striker_easy_1");

            Assert.Equal(new OnccVision(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f), ai.Vision);
            Assert.Equal((180, 900, 3600), (ai.ContactDefiniteTicks, ai.ContactStrongTicks, ai.ContactWeakTicks));
            Assert.Equal((3600, 18000, 36000), (ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks));
            Assert.Equal(1f, ai.EarshotRadius);
            Assert.Equal((20, 30, 40), (ai.DodgeReactFrames, ai.GoForGunChance, ai.RunPickupChance));
            Assert.Equal((0, 2), (ai.DefaultCombatId, ai.DefaultMeleeId));
            Assert.Equal((90, 240, 180, 40), (ai.DeadMakeSureDelay, ai.InvestigateBodyDelay, ai.LostContactDelay, ai.DeadTauntChance));
            Assert.Equal(OnccAiFlags.EnableMeleeFireDodge | OnccAiFlags.RunAwayDodge, ai.Flags);
            Assert.Equal((1f, 1f, 0.85f), (ai.RotationSpeed, ai.DodgeTimeScale, ai.DodgeWeightScale));
            Assert.Equal(OnccAi.Default with { Vocalisations = ai.Vocalisations }, ai);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void TCTF_lite_1_sees_250_with_a_55_75_central_cone()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var v = ClassAi(data, 1, "TCTF_lite_1").Vision;

            Assert.Equal((250f, 150f), (v.CentralDistance, v.PeripheralDistance));
            Assert.Equal((40f, 55f, 75f, 80f, 115f), (Degrees(v.VerticalRange), Degrees(v.CentralRange), Degrees(v.CentralMax),
                Degrees(v.PeripheralRange), Degrees(v.PeripheralMax)));
        }
    }

    /// <summary>
    /// The 22 classes ai.md §1.2 compared; levels 1–4 place 51 classes in all (the civilians, bd_*, the story
    /// characters), each read from the first of levels 1–4 that places it.
    /// </summary>
    private static readonly string[] Level1To4Classes =
    {
        "thug_wh_1", "thug_wh_2", "thug_wh_3", "thug_wh_4", "thug_wh_5", "thug_mfg_1", "thug_air_1", "striker_easy_1",
        "striker_easy_2", "striker_easy_3", "striker_med_1", "striker_hard_1", "comguy_1", "comguy_2", "comguy_3",
        "TCTF_lite_1", "ninjabot", "CopfemA1", "mad_bomber", "barabus", "generic_male_2", "konoko_generic",
    };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_to_4_classes_share_vision_and_timers()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var found = new Dictionary<string, OnccAi>(StringComparer.Ordinal);
            foreach (int level in new[] { 1, 2, 3, 4 })
            {
                using var files = data.OpenLevel(level);
                foreach (string name in PlacementLoader.Read(files.Level).Select(p => p.ClassName).Distinct())
                    if (!found.ContainsKey(name) && CharacterLoader.Find(files, name) is { } oncc) found[name] = Oncc.ReadAi(oncc);
            }

            Assert.Superset(new SortedSet<string>(Level1To4Classes), new SortedSet<string>(found.Keys));
            Assert.Equal(51, found.Count);
            Assert.Equal(12, found.Values.Count(ai => ai.Vision.CentralDistance == 250));
            foreach (var (name, ai) in found)
            {
                // TCTF_lite_1 and the civilians (generic_male_*, generic_female_*) see 250 with a 55°/75° central cone.
                bool narrow = name == "TCTF_lite_1" || name.StartsWith("generic_", StringComparison.Ordinal);
                var expected = narrow
                    ? OnccAi.Default.Vision with { CentralDistance = 250, CentralRange = ai.Vision.CentralRange, CentralMax = ai.Vision.CentralMax }
                    : OnccAi.Default.Vision;
                Assert.True(expected == ai.Vision, $"{set} {name}: {ai.Vision}");
                Assert.True((180, 900, 3600, 3600, 18000, 36000, 1f) == (ai.ContactDefiniteTicks, ai.ContactStrongTicks,
                    ai.ContactWeakTicks, ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks, ai.EarshotRadius), $"{set} {name} timers");
                if (narrow) Assert.Equal((55f, 75f), (Degrees(ai.Vision.CentralRange), Degrees(ai.Vision.CentralMax)));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_vocalisations_are_ambient_lines_at_chance_100()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var v = ClassAi(data, 1, "striker_easy_1").Vocalisations;
            using var library = SoundLibraryLoader.Load(data, 1);

            foreach (var line in new[] { AiVocalisation.Startle, AiVocalisation.Alert, AiVocalisation.Pursue })
            {
                Assert.NotEqual("", v.Line(line));
                Assert.Equal(100, v.Chance(line));
                Assert.NotNull(library.Ambient(v.Line(line)));
            }
            Assert.Equal(("", 0), (v.Line(AiVocalisation.Cower), v.Chance(AiVocalisation.Cower)));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Placement_ai_fields_match_the_survey()
    {
        static string Alert(CharacterPlacement p) => string.Join("/", p.Alert);
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var levels = new[] { 1, 2, 3, 4 }.ToDictionary(n => n, n =>
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                return PlacementLoader.Read(file).Where(p => !p.IsPlayer).ToList();
            });

            Assert.Equal(new[] { 57, 38, 64, 49 }, levels.Values.Select(l => l.Count));
            Assert.Equal(new[] { 3, 4, 12, 12 }, levels.Values.Select(l => l.Count(p => p.NonCombatant)));
            Assert.All(levels.Values.SelectMany(l => l), p => Assert.False(p.Omniscient));

            var alerts = levels[1].GroupBy(Alert).ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(30, alerts["Low/Low/Low/Medium"]);
            Assert.Equal(13, alerts["Lull/Lull/Low/Medium"]);
            Assert.Equal(10, alerts["Low/Lull/Low/Medium"]);
            Assert.Equal(23, levels[2].Count(p => Alert(p) == "Low/Low/Low/Medium"));
            Assert.All(levels[1], p => Assert.Equal("Look/Forget/Look/Look ReturnToJob", $"{string.Join("/", p.Pursuit)} {p.LostContact}"));

            Assert.Equal(new[] { 16u, 16u }, levels[1].Where(p => p.AlarmGroups != 0).Select(p => p.AlarmGroups));
            Assert.Equal(new[] { 2u, 4u, 8192u, 16384u }, levels[2].Where(p => p.AlarmGroups != 0).Select(p => p.AlarmGroups).Order());
            Assert.Equal(2, levels[1].Count(p => p.InAlarmGroup(4)));
            Assert.DoesNotContain(levels[3].Concat(levels[4]), p => p.AlarmGroups != 0);
        }
    }
}
