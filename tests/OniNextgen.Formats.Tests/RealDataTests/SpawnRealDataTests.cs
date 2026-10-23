using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Spawning and the character commands on levels 1 and 2, both sets (scripted-characters.md §13, §17; R-Hypo's numbers).</summary>
public class SpawnRealDataTests(ITestOutputHelper output)
{
    private static IEnumerable<(string Set, LevelWorld World)> Worlds(int number, bool scripts = false)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            yield return (set, new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = scripts }));
        }
    }

    /// <summary>The <c>ai2_spawn</c> calls of the level's scripts and the names they give.</summary>
    private static (int Calls, IReadOnlySet<string> Names) Spawns(LevelWorld world)
    {
        var calls = world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => c.Name == "ai2_spawn" && c.Args.Count > 0).ToList();
        var names = calls.Select(c => c.Args[0] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" })
            .ToHashSet(StringComparer.Ordinal);
        return (calls.Count, names);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_spawns_51_placements_and_starts_with_only_the_player()
    {
        foreach (var (set, world) in Worlds(1, scripts: true))
        {
            world.Start();
            var konoko = Assert.Single(world.Characters.All);
            Assert.Equal(("char_0", 0), (konoko.Name, konoko.Index));
            Assert.Same(konoko, world.Characters.Find(BslValue.Of("char_0")));

            var (calls, names) = Spawns(world);
            Assert.Equal((79, 51), (calls, names.Count));
            Assert.All(names, n => Assert.NotNull(world.Characters.Spawn(n)));
            Assert.Equal(52, world.Characters.All.Count);
            // Each once, but for the three CanSpawnMultiple placements.
            Assert.Equal(new[] { "Bay6_Neutral_2", "griffin", "kerr" },
                names.Where(n => world.Characters.Spawn(n) is not null).Order(StringComparer.Ordinal));
            Assert.Empty(world.Log.MissingObjects);
            var flash = world.Characters.Find(BslValue.Of("dum_hit_flash"))!;
            Assert.Equal((Teams.Syndicate, flash.Fighter.Setup.Stats.Health + 10), (flash.Fighter.Team, flash.Fighter.Health));
            output.WriteLine($"{set}: {calls} calls, {names.Count} names, dum_hit_flash health {flash.Fighter.Health}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2_lacks_backup_thug_1_and_creates_muro_at_flag_0()
    {
        foreach (var (set, world) in Worlds(2, scripts: true))
        {
            world.Start();
            var (calls, names) = Spawns(world);
            Assert.Equal((45, 37), (calls, names.Count));
            Assert.Equal(new[] { "backup_thug_1" }, names.Where(n => world.Characters.Spawn(n) is null));
            Assert.Equal(1, world.Log.MissingObjects["character backup_thug_1"]);

            world.Scripts.Execute("chr_create 1050 start");
            var muro = world.Characters.Find(BslValue.Of(1050))!;
            var flag = world.Data.Objects.Flags[0];
            Assert.Equal(("muro_generic", Teams.TCTF), (muro.Fighter.Setup.Name, muro.Fighter.Team));
            Assert.True(Vector3.Distance(new Vector3(flag.Position.X, 0, flag.Position.Z), new Vector3(muro.Fighter.Position.X, 0, muro.Fighter.Position.Z)) < 1e-3f);
            Assert.Equal(flag.Facing, muro.Fighter.Facing, 4);
            output.WriteLine($"{set}: muro at {muro.Fighter.Position}, facing {muro.Fighter.Facing}, weapon {muro.Fighter.Weapon?.Class.Name ?? "none"}");
        }
    }

    /// <summary>
    /// Playtest 1 ("pickups have no model"): the game settings name each power-up's model and glow, and level0 has
    /// them.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_power_up_has_a_model_and_a_glow_in_level0()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var looks = GameSettingsPowerUps.Read(data.Globals);
            Assert.Equal(new[] { "powerup_ammo", "powerup_cell", "powerup_hypo", "powerup_shield", "powerup_invis", "powerup_lsi" },
                looks.Select(l => l.Model));
            Assert.Equal(new[] { "glowtex_ammo", "glowtex_cell", "glowtex_hypo", "glowtex_shield", "glowtex_invis", "glowtex_lsi" },
                looks.Select(l => l.Glow));
            Assert.Equal(new[] { 5f, 5, 5, 5, 5, 6 }, looks.Select(l => l.GlowSize.X));
            Assert.All(looks, l => Assert.Equal(l.GlowSize.X, l.GlowSize.Y));
            Assert.All(looks.SkipLast(1), l => Assert.True(data.Globals.TryFind("M3GM" + l.Model, out _), l.Model));
            Assert.False(data.Globals.TryFind("M3GMpowerup_lsi", out _));   // the LSI's model is in level 1's file
            using (var one = data.OpenLevel(1)) Assert.True(one.Level.TryFind("M3GMpowerup_lsi", out _));
            Assert.All(looks, l => Assert.True(data.Globals.TryFind("TXMP" + l.Glow, out _), l.Glow));
            Assert.Equal(looks, Armory.Load(data).PowerUps);
            output.WriteLine($"{set}: {string.Join(", ", looks.Select(l => l.Model))}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Hypo_numbers_are_the_datas()
    {
        // R-Hypo's constants: ONGS 0x08 MaxOverhealthFactor, 0x0C NormalHypoStrength, 0x10 OverhealthHypoStrength;
        // ONCC 0x064 HypoRegenerationRate in every class of level0 and levels 1–2.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ongs = data.Globals.Instances.First(d => d.Tag == GameSettingsSounds.Id && !d.IsPlaceholder);
            var r = new InstanceReader(new InstanceRef(data.Globals, ongs.Index), GameSettingsSounds.Id);
            Assert.Equal((Fighter.MaxOverhealth, Fighter.HypoStrength, Fighter.OverhealthHypoStrength),
                (r.ReadSingle(0x08), r.ReadSingle(0x0C), r.ReadSingle(0x10)));
            var rates = new List<int>();   // AE keeps the classes in level0, vanilla in the level files
            using var one = data.OpenLevel(1);
            using var two = data.OpenLevel(2);
            foreach (var file in new[] { data.Globals, one.Level, two.Level })
                rates.AddRange(file.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder)
                    .Select(d => (int)new InstanceReader(new InstanceRef(file, d.Index), Oncc.Id).ReadUInt16(0x064)));
            Assert.NotEmpty(rates);
            Assert.All(rates, rate => Assert.Equal(Fighter.HypoTicks, rate));
            output.WriteLine($"{set}: {rates.Count} classes, hypo rate {Fighter.HypoTicks}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_pre_placed_corpse_of_levels_1_and_2_has_its_character_loaded_to_be_drawn()
    {
        // Playtest 2: Chang's body (level 1's CRSA corpse, bay 3) was decoded but never drawn. Its class is not a
        // placement's, so it is loaded for the corpse alone; level 2's bd_4/bd_5 likewise.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (var number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var placed = level.Characters.Corpses.Placed;
                Assert.NotEmpty(placed);
                foreach (var corpse in placed)
                {
                    Assert.NotNull(corpse.BonePose);
                    var character = level.CorpseClasses[corpse.ClassName];
                    Assert.Equal(corpse.BonePose!.Length, character.Body.Parts.Count);
                    output.WriteLine($"{set} level {number}: {corpse.ClassName} at {corpse.Position}");
                }
                Assert.Equal(placed.Select(p => p.ClassName).Distinct().Order(), level.CorpseClasses.Keys.Order());
            }
        }
    }
}
