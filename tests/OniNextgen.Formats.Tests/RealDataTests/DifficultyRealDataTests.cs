using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The three ONGS difficulty columns reach the level data and the level world (milestone 6 Task 5; ai.md §4.5), both data sets.</summary>
public class DifficultyRealDataTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Three_columns_match_ai_md()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            Assert.Equal(new DifficultyFactors(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f), level.DifficultyColumns[Difficulty.Easy]);
            Assert.Equal(DifficultyFactors.Normal, level.DifficultyColumns[Difficulty.Normal]);
            Assert.Equal(new DifficultyFactors(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1), level.DifficultyColumns[Difficulty.Hard]);
            Assert.Equal(DifficultyFactors.Normal, level.Difficulty);   // 5b-1's property stays the Normal column
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_player_health_on_easy_is_scaled()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var health = new Dictionary<Difficulty, (int Player, int Enemy)>();
            string enemy = level.Placements.First(p => !p.IsPlayer && p.Team == CharacterTeam.Syndicate).Name;
            foreach (var difficulty in Enum.GetValues<Difficulty>())
            {
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false, Difficulty = difficulty });
                world.Start();
                var spawned = world.Characters.Spawn(enemy, force: true)!;
                health[difficulty] = (world.Player!.MaxHealth, spawned.Fighter.MaxHealth);
                Assert.Equal(world.Player.MaxHealth, world.Player.Health);
            }
            Assert.True(health[Difficulty.Normal].Player > 0, set);
            Assert.Equal(DifficultyRules.ScaleHealth(health[Difficulty.Normal].Player, 1.3f), health[Difficulty.Easy].Player);
            Assert.Equal(health[Difficulty.Normal].Player, health[Difficulty.Hard].Player);
            Assert.Equal(health[Difficulty.Normal].Enemy, health[Difficulty.Easy].Enemy);
            Assert.Equal(DifficultyRules.ScaleHealth(health[Difficulty.Normal].Enemy, 1.25f), health[Difficulty.Hard].Enemy);
        }
    }
}
