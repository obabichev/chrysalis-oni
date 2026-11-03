using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The class and placement AI data of levels 1–4, the combat profiles and the difficulty factors against the survey
/// (ai.md §1.1, §1.2, §4.5, §8), both data sets.
/// </summary>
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

    private static IReadOnlyDictionary<int, CombatProfile> Profiles(GameData data) => CombatProfiles.Read(data.Globals);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_has_19_profiles_with_ids_0_to_16_207_208()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);

            Assert.Equal(Enumerable.Range(0, 17).Concat(new[] { 207, 208 }), Profiles(data).Keys.Order());
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_0_Stand_and_Fire()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[0];

            Assert.Equal("Stand_and_Fire", p.Name);
            Assert.All(p.Behaviors, b => Assert.Equal(CombatBehavior.HoldAndFire, b));
            Assert.Equal((120f, 40f, 200f), (p.MediumRange, p.ShortRange, p.PursuitDistance));
            Assert.Equal((MeleeOverride.IfPunched, NoGunBehavior.Melee), (p.MeleeOverride, p.NoGun));
            Assert.Equal(new CombatPanic(Hurt: 1200, GunFire: 900, Melee: 600, Sight: 600), p.Panic);
            Assert.Equal(new CombatAlarm(300, 80, 0, 30, 360), p.Alarm);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_14_Alarm_Guard()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[14];

            Assert.Equal("Alarm Guard", p.Name);
            Assert.Equal(new[] { CombatBehavior.FiringCharge, CombatBehavior.HoldAndFire, CombatBehavior.Melee,
                CombatBehavior.HoldAndFire, CombatBehavior.FiringCharge }, p.Behaviors);
            Assert.Equal(CombatBehavior.Melee, p.Behavior(CombatRange.ShortRange));
            Assert.Equal(1000f, p.PursuitDistance);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_6_Pursuit_has_pursuit_distance_0()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[6];

            Assert.Equal(("Pursuit", 0f), (p.Name, p.PursuitDistance));
            Assert.Equal(CombatBehavior.HoldAndFire, p.Behavior(CombatRange.ShortRange));
            Assert.Equal(CombatBehavior.FiringCharge, p.Behavior(CombatRange.LongRange));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_2_searches_1000_and_pursues_400()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[2];

            Assert.Equal(("Shoot_and_Fight", 1000f, 400f), (p.Name, p.Alarm.SearchDistance, p.PursuitDistance));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_15_Non_Combatant_panics_600_four_times()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[15];

            Assert.Equal("Non-Combatant", p.Name);
            Assert.Equal(new CombatPanic(600, 600, 600, 600), p.Panic);
            Assert.All(p.Behaviors, b => Assert.Equal(CombatBehavior.None, b));
        }
    }

    /// <summary>
    /// Every profile against OniSplit's BINACJBOCombat.xml (AE level0; vanilla level0 is byte-identical [D]). OniSplit
    /// labels the four panic slots Hurt, GunFire, Melee, Sight; they are stored melee, gunfire, sight, hurt [L], so its
    /// "Hurt" is our Melee, its "Melee" our Sight and its "Sight" our Hurt.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Profiles_match_OniSplit_xml()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ours = Profiles(data);
            var xml = XDocument.Load(Path.Combine(RealData.Reference!, "ae", "level0_Final", "xml", "BINACJBOCombat.xml"))
                .Descendants("CMBT").Select(c => c.Element("OSD")!).ToList();

            Assert.Equal(19, xml.Count);
            foreach (var x in xml)
            {
                string V(string path) => path.Split('/').Aggregate(x, (e, name) => e.Element(name)!).Value.Trim();
                float F(string path) => float.Parse(V(path), CultureInfo.InvariantCulture);
                int I(string path) => int.Parse(V(path), CultureInfo.InvariantCulture);
                var p = ours[I("CombatId")];
                Assert.Equal(V("Name"), p.Name);
                Assert.Equal(x.Element("Behaviors")!.Elements().Select(e => e.Value.Trim()), p.Behaviors.Select(b => b.ToString()));
                Assert.Equal(new[] { "LongRange", "MediumRange", "ShortRange", "MediumRetreat", "LongRetreat" },
                    x.Element("Behaviors")!.Elements().Select(e => e.Name.LocalName));
                Assert.Equal((F("Combat/MediumRange"), V("Combat/MeleeOverride"), V("Combat/NoGunBehavior"), F("Combat/ShortRange"),
                    F("Combat/PursuitDistance")), (p.MediumRange, p.MeleeOverride.ToString(), p.NoGun.ToString(), p.ShortRange, p.PursuitDistance));
                Assert.Equal(new CombatPanic(Hurt: I("Panic/Sight"), GunFire: I("Panic/GunFire"), Melee: I("Panic/Hurt"), Sight: I("Panic/Melee")), p.Panic);
                Assert.Equal(new CombatAlarm(F("Alarm/SearchDistance"), F("Alarm/EnemyIgnoreDistance"), F("Alarm/EnemyAttackDistance"),
                    I("Alarm/DamageThreshold"), I("Alarm/FightTimer")), p.Alarm);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Difficulty_factors()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var f = DifficultySettings.Read(data.Globals);

            Assert.Equal(new DifficultyFactors(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f), f[Difficulty.Easy]);
            Assert.Equal(DifficultyFactors.Normal, f[Difficulty.Normal]);
            Assert.Equal(new DifficultyFactors(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1), f[Difficulty.Hard]);
        }
    }

    /// <summary>Every CHAR combat id of levels 1–4 names a profile or is −1 (ai.md §1.1); the loader keeps them and Normal.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_to_4_combat_id_resolves()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var profiles = Profiles(data);
            var ids = new SortedSet<int>();
            foreach (int n in new[] { 1, 2, 3, 4 })
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                ids.UnionWith(PlacementLoader.Read(file).Where(p => !p.IsPlayer).Select(p => p.CombatId));
            }

            Assert.Equal(new[] { -1, 0, 2, 3, 4, 5, 6, 9, 14 }, ids);
            Assert.All(ids.Where(id => id != -1), id => Assert.True(profiles.ContainsKey(id), $"CMBT {id}"));

            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var warnings = new List<string>();
            Assert.Equal(19, level.CombatProfiles.Count);
            Assert.Equal(DifficultyFactors.Normal, level.Difficulty);
            Assert.All(level.Placements, p => level.CombatProfile(p.CombatId, warnings.Add));
            Assert.Empty(warnings);
            Assert.Same(CombatProfile.BuiltIn, level.CombatProfile(-1));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_eye_estimate_is_within_3_units_of_its_head_bone()
    {
        // Ruling "Eye, view axis and target points": vision estimates the eye from the capsule (2 under its top) instead
        // of posing the head bone as the original does [L]. striker_easy_1 standing idle (STRIKEidle2), both sets: capsule
        // top 20.66, eye 18.66, head bone 17.74 (measured).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var striker = CombatClassLoader.LoadPlaced(data, 1).First(c => c.Name == "striker_easy_1");
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var f = world.Spawn(FighterSetup.From(striker), Vector3.Zero, 0, IdleBrain.Instance, team: Teams.Syndicate);
            for (int i = 0; i < 30; i++) world.Step();
            var head = f.Shape.BoneTransform(f.Controller, CharacterPoser.Frame(f.Controller), (int)Bone.Head).Translation;
            var eye = AiVision.Eye(f);
            Assert.True(MathF.Abs(eye.Y - head.Y) <= 3, $"{set}: eye {eye.Y:0.00}, head bone {head.Y:0.00}");
            Assert.True(new Vector2(head.X, head.Z).Length() <= 3, $"{set}: head bone {head} off the feet axis");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Shot_particles_carry_their_ai_dodge_and_alert_radii()
    {
        // Every class in each weapon's shot slots' emitter trees with an AI radius, dodge/alert. w1 and w2, what the
        // enemies of levels 1–3 mostly carry, have none: against them only the firing spread is a threat.
        var sets = new List<string>();
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            string Tree(string name, int depth, HashSet<string> seen)
            {
                if (depth > 5 || !seen.Add(name) || armory.Particles.Find(name) is not { } c) return "";
                string here = c.Data.AIDodgeRadius > 0 || c.Data.AIAlertRadius > 0 ? $"{name} {c.Data.AIDodgeRadius:0.##}/{c.Data.AIAlertRadius:0.##}; " : "";
                return here + string.Concat(c.Data.Emitters.Select(em => Tree(em.ClassName, depth + 1, seen)));
            }
            sets.Add(string.Join(", ", new[] { "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc", "w8_mbo", "w9_scr", "w10_sni", "w11_ba1" }.Where(n => armory.Find(n) is not null).Select(name =>
                name + ": " + string.Concat(armory.Find(name)!.Data.Slots.Where(sl => sl.IsShot).Select(sl => Tree(sl.ClassName, 0, new HashSet<string>()))))));
        }
        Assert.Equal(sets[0], sets[^1]);   // AE = vanilla
        Assert.Equal("w1_tap: , w2_sap: , w3_phr: w3_phr_p01 20/50; , w4_psm: w4_psm_p01a 20/50; , w5_sbg: w5_sbg_p01 35/20; , w6_vdg: w6_vdg_p01 0/40; , "
            + "w7_scc: w7_scc_p01 20/60; , w8_mbo: w8_mbo_p01 0/50; , w9_scr: w9_scr_e02 40/90; w9_scr_p01 60/100; , w10_sni: w10_sni_p01 40/60; , w11_ba1: w11_ba1_p01 25/70; ", sets[0]);
    }
}
