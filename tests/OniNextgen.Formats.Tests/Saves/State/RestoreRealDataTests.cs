using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Every level of both sets on a flat floor: real classes, real scripts, real particles (spec §8.3, §8.4). Real collision is scripts/saves-check.sh's.</summary>
public class RestoreRealDataTests(ITestOutputHelper output)
{
    private static readonly int[] Levels = { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_restores_and_runs_on_equal()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in Levels.Where(data.LevelNumbers.Contains))
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var options = new LevelWorldOptions { AutoDismissModals = true };
                BoxCollisionWorld Floor() => BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var floor = Floor();
                var world = new LevelWorld(level, floor, floor, options);
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
                LevelWorld Fresh()
                {
                    var box = Floor();
                    return new LevelWorld(level, box, box, options);
                }
                TwinRun.Check(world, Fresh, seed: number, windows: 2, ticks: 600, maxGap: 300);
                var bytes = world.Capture("test").ToBytes();
                output.WriteLine($"{set} level {number}: ticks {world.Tick}, {world.Combat.Fighters.Count} fighters, {world.Combat.Particles.Particles.Count} particles, {bytes.Length / 1024} KB");
            }
        }
    }
}
