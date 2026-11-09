using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>R-Class on the real data (ai.md §1.3): Hard's class upgrades, random costumes on every difficulty, their determinism and saves.</summary>
public class ClassVariantsRealDataTests
{
    private const CharacterFlags Costume = CharacterFlags.RandomCostume, Upgrade = CharacterFlags.UpgradeDifficulty;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_variant_tables_match_ai_md()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int costumes = 0, upgrades = 0;
            foreach (int n in data.LevelNumbers)
            {
                using var files = data.OpenLevel(n);
                var variants = ClassVariants.Load(files);
                var placements = PlacementLoader.Read(files.Level);
                costumes += placements.Count(p => (p.Flags & Costume) != 0);
                upgrades += placements.Count(p => (p.Flags & Upgrade) != 0);
                Assert.DoesNotContain(placements, p => p.IsPlayer && (p.Flags & (Costume | Upgrade)) != 0);
                // Every flagged placement's class has a variant.
                Assert.All(placements.Where(p => (p.Flags & (Costume | Upgrade)) != 0), p => Assert.NotNull(variants.VariantOf(p.ClassName)));
                if (n == 1)
                {
                    Assert.Equal("striker_med", variants.UpgradeOf("striker_easy"));
                    Assert.Equal("tctf_swat", variants.UpgradeOf("TCTF_lite"));
                    Assert.Null(variants.UpgradeOf("striker_hard"));
                    // Vanilla's level 1 file carries no medium striker, so its strikers have nothing to become on Hard.
                    Assert.Equal(set == "ae" ? 3 : 0, variants.ClassesOf("striker_med").Count);
                }
            }
            Assert.Equal((187, 114), (costumes, upgrades));
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Hard_upgrades_and_every_difficulty_varies_costumes()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        var flagged = level.Placements.Where(p => (p.Flags & (Costume | Upgrade)) != 0).ToList();
        foreach (var difficulty in Enum.GetValues<Difficulty>())
        {
            var drawn = Draw(level, difficulty, flagged, rounds: 8);
            foreach (var p in flagged)
            {
                var classes = drawn[p.Name];
                string variant = level.Variants.VariantOf(p.ClassName)!;
                bool upgraded = difficulty == Difficulty.Hard && (p.Flags & Upgrade) != 0;
                var allowed = level.Variants.ClassesOf(upgraded ? level.Variants.UpgradeOf(variant)! : variant);
                if (upgraded || (p.Flags & Costume) != 0)
                {
                    Assert.All(classes, c => Assert.Contains(c, allowed));
                    Assert.True(classes.Distinct().Count() > 1, $"{difficulty} {p.Name}: always {classes[0]}");
                }
                else Assert.All(classes, c => Assert.Equal(p.ClassName, c));
            }
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void On_easy_and_normal_a_costume_is_looks_only_and_on_hard_the_whole_class()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var level = LevelDataLoader.Load(data, 8, Armory.Load(data), new LevelDataOptions(Scripts: false));
        // striker_hard_1 has 45 health, striker_hard_2/3 70: the costume that changes most.
        var costumed = level.Placements.Where(p => (p.Flags & Costume) != 0 && (p.Flags & Upgrade) == 0 && p.ClassName.StartsWith("striker_hard_", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(costumed);
        foreach (var difficulty in Enum.GetValues<Difficulty>())
        {
            var world = World(level, difficulty);
            var seen = new HashSet<string>();
            for (int round = 0; round < 6; round++)
                foreach (var p in costumed)
                {
                    var f = world.Characters.Spawn(p.Name, force: true)!.Fighter;
                    var placed = level.Setups[p.ClassName];
                    var drawn = level.Setups[f.Name];
                    seen.Add(f.Name);
                    if (difficulty == Difficulty.Hard || f.Name == p.ClassName)
                    {
                        Assert.Same(drawn.Ai, f.Setup.Ai);
                        Assert.Equal(drawn.Stats, f.Setup.Stats);
                    }
                    else
                    {
                        Assert.Same(placed.Ai, f.Setup.Ai);
                        Assert.Equal(placed.Stats, f.Setup.Stats);
                        Assert.Equal(placed.Shooter, f.Setup.Shooter);
                        Assert.Same(drawn.Moves, f.Setup.Moves);
                        Assert.Same(drawn.Shape, f.Setup.Shape);
                    }
                }
            Assert.True(seen.Count > 1, $"{difficulty}: always {string.Join(",", seen)}");
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Draws_are_deterministic_and_an_upgraded_class_takes_its_own_default_melee_profile()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        var flagged = level.Placements.Where(p => (p.Flags & (Costume | Upgrade)) != 0).ToList();
        Assert.Equal(Draw(level, Difficulty.Hard, flagged, 3), Draw(level, Difficulty.Hard, flagged, 3));
        Assert.Equal(Draw(level, Difficulty.Normal, flagged, 3), Draw(level, Difficulty.Normal, flagged, 3));

        var world = World(level, Difficulty.Hard);
        var comguy = world.Characters.Spawn("Top_Comguy_1", force: true)!;   // striker_easy_1, melee id 2 = its class's default
        Assert.StartsWith("striker_med_", comguy.Fighter.Name);
        Assert.Equal(2, level.Setups["striker_easy_1"].Ai.DefaultMeleeId);
        Assert.Equal(comguy.Fighter.Setup.Ai.DefaultMeleeId, AiProfile.For(comguy, world).Melee!.Id);
        Assert.NotEqual(2, comguy.Fighter.Setup.Ai.DefaultMeleeId);
    }

    [RealDataFact(RealData.AeVar)]
    public void A_saved_world_keeps_the_drawn_classes_and_draws_on_as_the_unsaved_one()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        foreach (var difficulty in new[] { Difficulty.Hard, Difficulty.Normal })
            SavedDraws(level, difficulty);
    }

    private static void SavedDraws(LevelData level, Difficulty difficulty)
    {
        var flagged = level.Placements.Where(p => (p.Flags & (Costume | Upgrade)) != 0).ToList();
        var world = World(level, difficulty);
        foreach (var p in flagged.Take(8)) world.Characters.Spawn(p.Name, force: true);
        var twin = new LevelWorld(level, Floor(level), Floor(level), Options(difficulty));
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Equal(world.Characters.All.Select(c => (c.Name, c.Fighter.Name, c.Fighter.MaxHealth)), twin.Characters.All.Select(c => (c.Name, c.Fighter.Name, c.Fighter.MaxHealth)));
        // A costume restores as the costume (the placed class's AI block), never as the class it looks like.
        Assert.Equal(world.Characters.All.Select(c => c.Fighter.Setup.Ai), twin.Characters.All.Select(c => c.Fighter.Setup.Ai));
        var next = flagged.Select(p => world.Characters.Spawn(p.Name, force: true)!.Fighter.Name).ToList();
        var twinNext = flagged.Select(p => twin.Characters.Spawn(p.Name, force: true)!.Fighter.Name).ToList();
        Assert.Equal(next, twinNext);
    }

    private static Dictionary<string, List<string>> Draw(LevelData level, Difficulty difficulty, IReadOnlyList<CharacterPlacement> placements, int rounds)
    {
        var world = World(level, difficulty);
        var drawn = placements.ToDictionary(p => p.Name, _ => new List<string>());
        for (int round = 0; round < rounds; round++)
            foreach (var p in placements)
                drawn[p.Name].Add(world.Characters.Spawn(p.Name, force: true)!.Fighter.Name);
        return drawn;
    }

    private static BoxCollisionWorld Floor(LevelData level) => BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);

    private static LevelWorldOptions Options(Difficulty difficulty) => new() { Scripts = false, Difficulty = difficulty };

    private static LevelWorld World(LevelData level, Difficulty difficulty)
    {
        var floor = Floor(level);
        var world = new LevelWorld(level, floor, floor, Options(difficulty));
        world.Start();
        return world;
    }
}

/// <summary>
/// Saves e2e fix (2026-11-08): a world full of drawn costumes and upgrades restores and runs on equal, on Normal and Hard (levels 8 and 9 of
/// AE, the most costume placements and the level whose end-to-end pair parted). The pair parted in Godot's collision, not here: this pins
/// that the simulation's side of the costumes is whole.
/// </summary>
[Collection(OniNextgen.Formats.Tests.Saves.State.StateManifestCollection.Name)]
public class ClassVariantsRestoreRealDataTests
{
    [RealDataFact(RealData.AeVar)]
    public void A_level_full_of_costumes_restores_and_runs_on_equal_on_normal_and_hard()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        var armory = Armory.Load(data);
        foreach (int number in new[] { 8, 9 })
        {
            using var level = LevelDataLoader.Load(data, number, armory);
            foreach (var difficulty in new[] { Difficulty.Normal, Difficulty.Hard })
            {
                var options = new LevelWorldOptions { AutoDismissModals = true, Difficulty = difficulty };
                BoxCollisionWorld Floor() => BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var floor = Floor();
                var world = new LevelWorld(level, floor, floor, options);
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer && (p.Flags & (CharacterFlags.RandomCostume | CharacterFlags.UpgradeDifficulty)) != 0))
                    world.Characters.Spawn(p.Name, force: true);
                Assert.Contains(world.Combat.Fighters, f => f.Setup.Name != (world.Characters.Of(f)?.Placement?.ClassName ?? f.Setup.Name));
                OniNextgen.Formats.Tests.Saves.State.TwinRun.Check(world, () =>
                {
                    var box = Floor();
                    return new LevelWorld(level, box, box, options);
                }, seed: number, windows: 2, ticks: 400, maxGap: 300);
            }
        }
    }
}
