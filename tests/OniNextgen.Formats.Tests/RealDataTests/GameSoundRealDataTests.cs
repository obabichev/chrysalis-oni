using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Placed sounds, sound-animation tables, class, event, animation and impact sounds against sound.md §4, §7, §10.</summary>
public class GameSoundRealDataTests
{
    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) <= 0.01f, $"expected {expected}, got {actual}");

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konokos_heavy_blows_name_her_shout_slots_and_each_line_is_an_ambient_without_a_subtitle()
    {
        // R-Shout: TRAM 0x56 on the heavy punch and kick, the class's lines at chance 100; no subtitle pops up with a blow.
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var konoko = level.Setups["konoko_generic"];
            foreach (var (move, slot) in new[] { ("KONCOMpunch_heavy", AiVocalisation.SuperPunch), ("KONCOMkick_heavy", AiVocalisation.SuperKick) })
            {
                Assert.Equal((int)slot, konoko.Moves.Find(move)!.Vocalization);
                var (line, chance) = (konoko.Ai.Vocalisations.Line(slot), konoko.Ai.Vocalisations.Chance(slot));
                Assert.Equal(100, chance);
                Assert.NotNull(level.Sounds.Ambient(line));
                Assert.Null(level.Text.Subtitle(line));
            }
            Assert.Equal(-1, konoko.Moves.Find("KONCOMpunch_fw")?.Vocalization ?? -1);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_has_its_placed_sounds_and_each_names_an_ambient()
    {
        var counts = new Dictionary<int, int>
        {
            [1] = 117, [2] = 75, [3] = 144, [4] = 63, [6] = 109, [8] = 213, [9] = 76, [10] = 108, [11] = 129, [12] = 20,
            [13] = 1, [14] = 112, [18] = 219, [19] = 76,
        };
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in data.LevelNumbers)
            {
                using var files = data.OpenLevel(level);
                var placed = PlacedSounds.ReadAll(files.Level);
                Assert.Equal(counts[level], placed.Count);
                using var library = SoundLibraryLoader.Load(data, level);
                Assert.All(placed, p => Assert.True(library.Ambient(p.Ambient) is not null, $"level {level}: {p.Ambient}"));
                if (level is 1 or 2)
                {
                    var (box, sphere, ambients) = level == 1 ? (82, 35, 19) : (23, 52, 19);
                    Assert.Equal((box, sphere, ambients), (placed.Count(p => p.Shape == SoundVolumeShape.Box),
                        placed.Count(p => p.Shape == SoundVolumeShape.Sphere), placed.Select(p => p.Ambient).Distinct().Count()));
                }
            }

            using var level1 = data.OpenLevel(1);
            var all = PlacedSounds.ReadAll(level1.Level);
            var first = all[0];
            Assert.Equal((8653u, "roomtone_small02", SoundVolumeShape.Box), (first.ObjectId, first.Ambient, first.Shape));
            Near(new Vector3(-656.30f, 90.59f, -607.65f), first.Position);
            Assert.Equal((new Vector3(-69, -91.5f, -182.5f), new Vector3(69, 91.5f, 182.5f)), (first.BoxMin, first.BoxMax));
            Assert.Equal((1f, 1f), (first.Volume, first.Pitch));
            var sphere1 = all.First(p => p.Shape == SoundVolumeShape.Sphere);
            Assert.Equal((8663u, "TransBox", 10f, 25f, 1f, 0.6f), (sphere1.ObjectId, sphere1.Ambient, sphere1.InnerRadius,
                sphere1.OuterRadius, sphere1.Volume, sphere1.Pitch));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level0_names_the_variant_class_and_event_sounds()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var placements = PlacementLoader.Read(files.Level);
            var sources = GameSoundSourcesLoader.Load(data, files, placements.Select(p => p.ClassName));
            Assert.Empty(sources.Issues);

            Assert.Equal(54, sources.Variants.Count);
            Assert.Equal(30, sources.Variants.Values.Sum(v => v.Entries.Count));
            Assert.Equal(new[]
            {
                new SoundAnimationEntry(45, "Any", "Animation", "KONOKOidle_spec3", "kon_snz"),
                new SoundAnimationEntry(0, "Any", "Animation", "KONOKOidle_spec2", "kon_yawn"),
                new SoundAnimationEntry(0, "Any", "Kick", "", "kon_kik"),
                new SoundAnimationEntry(0, "Any", "Jump", "", "kon_flip"),
                new SoundAnimationEntry(0, "Any", "Punch", "", "kon_pnch_lt"),
                new SoundAnimationEntry(0, "Any", "Slide", "", "kon_roll"),
                new SoundAnimationEntry(0, "Any", "Falling Flail", "", "kon_flip"),
            }, sources.Variants["Konoko"].Entries);

            Assert.Equal(new[]
            {
                "", "door_fail", "door_lock", "", "use_hypo", "", "inventory_fail", "receive_ammo", "receive_cell", "receive_hypo",
                "receive_lsi", "compass", "objective_new", "objective_prompt", "objective_complete", "autosave", "", "",
            }, sources.Events.Events);
            Assert.Equal(new[] { "health_low", "health_over", "shield", "invis", "" }, sources.Events.Conditions);

            Assert.Equal(set == "ae" ? 65 : 54, sources.VariantParents.Count);
            // Table names keep the data's case (`ninja`, `Comguy`); lookups ignore it.
            Assert.Equal(new[] { "ninja", "Comguy", "striker", "Any" }, sources.VariantChain("ninja").Select(t => t.Variant));
            Assert.Equal(new[] { "Konoko", "Any" }, sources.VariantChain("konoko").Select(t => t.Variant));

            var konoko = sources.Classes["konoko_generic"];
            Assert.Equal("konoko", konoko.Variant);
            Assert.Equal(("konoko_hurt_light", "konoko_hurt_medium", "konoko_hurt_heavy", "konoko_death"),
                (konoko.HurtLight, konoko.HurtMedium, konoko.HurtHeavy, konoko.Death));
            Assert.Equal(("Light", "Footstep_Walk", "Footstep_RunSprint"),
                (konoko.ImpactModifier, konoko.AnimationImpacts[0], konoko.AnimationImpacts[14]));

            // Every named sound resolves, except the impact table's dangling id_run_hits.
            using var library = SoundLibraryLoader.Load(data, 1);
            Assert.All(sources.Ambients, a => Assert.True(library.Ambient(a) is not null, a));
            Assert.Equal(new[] { "id_run_hits" }, sources.Impulses.Where(i => library.Impulse(i) is null));
            Assert.Contains("door2_shrt", sources.Impulses);
            Assert.Contains("trigger_hit", sources.Impulses);
            Assert.Contains("trigger_active", sources.Ambients);
            Assert.Contains("kon_r_concrete", sources.Impulses);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Animation_sound_lists_and_the_impact_sound_table()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var file = set == "ae" ? data.Globals : InstanceFile.Open(data.FilePath(1));
            try
            {
                var withSounds = file.Instances.Where(d => d.Tag == Tram.Id && !d.IsPlaceholder)
                    .Select(d => new InstanceRef(file, d.Index))
                    .Where(t => Tram.ReadHeader(t).Parts.SoundCount > 0)
                    .ToDictionary(t => t.Descriptor.Name!, t => Tram.Read(t).Sounds);
                if (set == "ae")
                {
                    Assert.Equal(29, withSounds.Count);
                    Assert.Equal(11, withSounds.Values.SelectMany(s => s).Select(s => s.Name).Distinct().Count());
                    Assert.Contains(new TramSound("big_crack", 76), withSounds["TRAMKONCOMthrow_bk_k"]);
                }
                else Assert.Equal(5, withSounds.Count);
            }
            finally
            {
                if (!ReferenceEquals(file, data.Globals)) file.Dispose();
            }

            var impacts = ImpactDataLoader.Load(data.Globals);
            var names = impacts.Table.Effects.Select(e => e.Sound).OfType<string>().Distinct().ToList();
            Assert.Equal(105, names.Count);
            Assert.Contains("id_run_hits", names);
        }
    }
}
