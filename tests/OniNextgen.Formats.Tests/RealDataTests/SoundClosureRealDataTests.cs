using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>R-SndDecode's closure and the sound state on the real levels 1 and 2 (sound.md §10, §11).</summary>
public class SoundClosureRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_scripts_and_placed_volumes_of_levels_1_and_2_reach_only_existing_samples()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            // sound.md §10 counts level 2 as 83 → 183: without chr_talk's line (c02_62_11sci), which plays too.
            foreach (var (number, names, samples) in new[] { (1, 133, 289), (2, 84, 184) })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var (ambients, impulses) = SoundState.ScriptSounds(level.Scripts);
                var all = ambients.Concat(level.GameSounds.Placed.Select(p => p.Ambient)).DistinctBy(SoundLibrary.Key).ToList();
                var reached = level.Sounds.Closure(all, impulses);
                var known = all.Where(n => level.Sounds.Ambient(n) is not null).Concat(impulses.Where(n => level.Sounds.Impulse(n) is not null)).ToList();
                output.WriteLine($"{set} L{number}: {ambients.Count} script ambients, {impulses.Count} impulses, " +
                                 $"{level.GameSounds.Placed.Select(p => p.Ambient).Distinct().Count()} placed ambients → {all.Count + impulses.Count} names " +
                                 $"({known.Count} with a record) → {reached.Count} samples, unknown: {string.Join(", ", all.Concat(impulses).Except(known))}");
                // The scripts' "wait for the line" name pause has no record (sound.md §6.5); every other name has one.
                Assert.Equal((names, samples), (all.Count + impulses.Count, reached.Count));
                Assert.Equal(new[] { "pause" }, all.Concat(impulses).Except(known));
                Assert.All(reached, s => Assert.True(level.Sounds.HasSample(s), s));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Only_the_two_pistols_have_a_dry_fire_click_and_it_plays_in_levels_1_and_2()
    {
        // R-ManualReload: an empty pull without a reload plays the weapon's EmptyWeaponSound (weapons.md, ONWC 0x6D8).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var clicking = armory.Weapons.Values.Where(w => w.Data.EmptyWeaponSound.Length > 0).ToList();
            Assert.Equal(new[] { "w1_tap", "w2_sap" }, clicking.Select(w => w.Name).Order());
            Assert.All(clicking, w => Assert.Equal("weapon_empty", w.Data.EmptyWeaponSound));
            foreach (var number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var impulse = level.Sounds.Impulse("weapon_empty");
                Assert.NotNull(impulse);
                Assert.NotEmpty(level.Sounds.Closure(Array.Empty<string>(), new[] { "weapon_empty" }));
                output.WriteLine($"{set} L{number}: weapon_empty → group {impulse!.Group}");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1s_opening_cues_its_music_dialogue_and_particle_ambients_and_silence_never_changes_the_world()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            world.Start();
            var cues = world.Sound.Cues.ToList();
            ulong silentHash = 0;
            for (int i = 0; i < 600; i++)
            {
                world.Step();
                cues.AddRange(world.Sound.Cues.Where(c => c.Tick == world.Tick - 1));
            }
            var byKind = cues.GroupBy(c => c.Kind).ToDictionary(g => g.Key, g => g.Count());
            output.WriteLine($"{set}: {string.Join(", ", byKind.Select(k => $"{k.Key} {k.Value}"))}; " +
                             $"names {string.Join(" ", cues.Select(c => c.Name).Distinct().Take(30))}; warnings {string.Join("; ", level.Sounds.Warnings)}");
            Assert.Contains(cues, c => c.Kind == SoundCueKind.AmbientStart && c.Bus == SoundBus.Music);
            Assert.Contains(cues, c => c.Kind == SoundCueKind.DialogueStart);
            Assert.Contains(cues, c => c.Kind == SoundCueKind.AmbientStart && c.Slot >= SoundCue.ParticleSlotBase);   // forcefields
            Assert.Empty(level.Sounds.Warnings);
            Assert.Equal(0, world.Log.Errors);

            var again = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            again.Start();
            again.Sound.Silent = true;
            for (int i = 0; i < 600; i++) again.Step();
            silentHash = again.StateHash();
            Assert.Equal(world.StateHash(), silentHash);
        }
    }
}
