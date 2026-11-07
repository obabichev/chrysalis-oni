using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The death flow on a box world: Konoko dies, her die script runs and the level is lost (the death screen's cue).</summary>
public class DeathRealDataTests(ITestOutputHelper output)
{
    /// <summary>How long the die script may take to lose the level (the levels' own flow measured 481 ticks).</summary>
    private const int LoseWithin = 600;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Killing_konoko_in_levels_1_and_2_loses_the_level_without_script_errors()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, floor, floor,
                    new LevelWorldOptions { AutoDismissModals = true, ScriptSavePoints = true, Checkpoints = new MemoryCheckpointStore() });
                world.Start();
                for (int i = 0; i < 700; i++) world.Step();
                Assert.Equal(LevelOutcome.Playing, world.Outcome);
                Assert.True(world.Scripts.Execute("chr_set_health 0 0").Ok);
                int killedAt = world.Tick;
                for (int i = 0; i < LoseWithin && world.Outcome == LevelOutcome.Playing; i++) world.Step();
                Assert.False(world.Player!.Alive);
                Assert.Equal(LevelOutcome.Lost, world.Outcome);
                Assert.Equal(0, world.Log.Errors);
                output.WriteLine($"{set} L{number}: killed at tick {killedAt}, lost {world.Tick - killedAt} ticks later");
            }
        }
    }
}
