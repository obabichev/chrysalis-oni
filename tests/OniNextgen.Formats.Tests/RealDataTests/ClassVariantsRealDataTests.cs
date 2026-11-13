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

    [RealDataFact(RealData.AeVar)]
    public void Each_game_seed_draws_its_own_costumes_and_the_fixed_seed_is_the_default()
    {
        // R-Class, the user's ruling (2026-11-12): costumes vary with each new game. AE level 8 has the most costume placements.
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var level = LevelDataLoader.Load(data, 8, Armory.Load(data), new LevelDataOptions(Scripts: false));
        var costumed = level.Placements.Where(p => (p.Flags & Costume) != 0).ToList();
        Assert.True(costumed.Count >= 10);
        foreach (var difficulty in new[] { Difficulty.Normal, Difficulty.Hard })
        {
            var fixedSeed = Draw(level, difficulty, costumed, rounds: 1);
            // The checks' runs: the default options are the fixed seed 0, drawing as before.
            Assert.Equal(fixedSeed, Draw(level, difficulty, costumed, 1, costumeSeed: 0));
            var games = new[] { 1, 2, 977_123_457, -5 }.Select(seed => Draw(level, difficulty, costumed, 1, seed)).Prepend(fixedSeed).ToList();
            // Every two games differ somewhere, and each game draws alike every time it starts the level (Chapter Select, a level started again).
            for (int a = 0; a < games.Count; a++)
                for (int b = a + 1; b < games.Count; b++)
                    Assert.NotEqual(Flat(games[a]), Flat(games[b]));
            Assert.Equal(Flat(games[2]), Flat(Draw(level, difficulty, costumed, 1, 2)));
        }

        static string Flat(Dictionary<string, List<string>> drawn) => string.Join(";", drawn.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => $"{d.Key}={string.Join(",", d.Value)}"));
    }

    [RealDataFact(RealData.AeVar)]
    public void A_restore_keeps_the_games_costumes_whatever_seed_the_new_world_was_built_with()
    {
        // A death's restore, Continue and Chapter Select's level-LL build a world and read the snapshot into it: the costumes and the draws to come are
        // the saved game's, not the new world's seed.
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var level = LevelDataLoader.Load(data, 8, Armory.Load(data), new LevelDataOptions(Scripts: false));
        foreach (var difficulty in new[] { Difficulty.Normal, Difficulty.Hard })
        {
            SavedDraws(level, difficulty, costumeSeed: 31337, twinSeed: 0);
            SavedDraws(level, difficulty, costumeSeed: 31337, twinSeed: 4242);
        }
    }

    private static void SavedDraws(LevelData level, Difficulty difficulty, int costumeSeed = 0, int twinSeed = 0)
    {
        var flagged = level.Placements.Where(p => (p.Flags & (Costume | Upgrade)) != 0).ToList();
        var world = World(level, difficulty, costumeSeed);
        foreach (var p in flagged.Take(8)) world.Characters.Spawn(p.Name, force: true);
        var twin = new LevelWorld(level, Floor(level), Floor(level), Options(difficulty, twinSeed));
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Equal(world.Characters.All.Select(c => (c.Name, c.Fighter.Name, c.Fighter.MaxHealth)), twin.Characters.All.Select(c => (c.Name, c.Fighter.Name, c.Fighter.MaxHealth)));
        // A costume restores as the costume (the placed class's AI block), never as the class it looks like.
        Assert.Equal(world.Characters.All.Select(c => c.Fighter.Setup.Ai), twin.Characters.All.Select(c => c.Fighter.Setup.Ai));
        var next = flagged.Select(p => world.Characters.Spawn(p.Name, force: true)!.Fighter.Name).ToList();
        var twinNext = flagged.Select(p => twin.Characters.Spawn(p.Name, force: true)!.Fighter.Name).ToList();
        Assert.Equal(next, twinNext);
    }

    private static Dictionary<string, List<string>> Draw(LevelData level, Difficulty difficulty, IReadOnlyList<CharacterPlacement> placements, int rounds, int? costumeSeed = null)
    {
        var world = costumeSeed is { } seed ? World(level, difficulty, seed) : World(level, difficulty);
        var drawn = placements.ToDictionary(p => p.Name, _ => new List<string>());
        for (int round = 0; round < rounds; round++)
            foreach (var p in placements)
                drawn[p.Name].Add(world.Characters.Spawn(p.Name, force: true)!.Fighter.Name);
        return drawn;
    }

    private static BoxCollisionWorld Floor(LevelData level) => BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);

    private static LevelWorldOptions Options(Difficulty difficulty) => new() { Scripts = false, Difficulty = difficulty };

    private static LevelWorldOptions Options(Difficulty difficulty, int costumeSeed) => Options(difficulty) with { CostumeSeed = costumeSeed };

    private static LevelWorld World(LevelData level, Difficulty difficulty) => World(level, difficulty, null);

    private static LevelWorld World(LevelData level, Difficulty difficulty, int? costumeSeed)
    {
        var floor = Floor(level);
        var world = new LevelWorld(level, floor, floor, costumeSeed is { } seed ? Options(difficulty, seed) : Options(difficulty));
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
