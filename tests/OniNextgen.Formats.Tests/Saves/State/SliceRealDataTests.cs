using System.Diagnostics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Saves.State;

public class SliceRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Restore_cost_on_the_largest_level_is_measured()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 8, 12 })
            {
                var load = Stopwatch.StartNew();
                using var level = LevelDataLoader.Load(data, number, armory);
                double loadMs = load.Elapsed.TotalMilliseconds;
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions());
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
                for (int i = 0; i < 300; i++) world.Step();
                var capture = Stopwatch.StartNew();
                var snapshot = world.Capture("test");
                double captureMs = capture.Elapsed.TotalMilliseconds;
                byte[] bytes = snapshot.ToBytes();
                var restore = Stopwatch.StartNew();
                var b = new LevelWorld(level, collision, collision, new LevelWorldOptions());
                double ctorMs = restore.Elapsed.TotalMilliseconds;
                b.Restore(Snapshot.Parse(bytes));
                double restoreMs = restore.Elapsed.TotalMilliseconds;
                var again = b.Capture("test");
                Assert.Empty(snapshot.DifferingSections(again));   // the rows too, now that the particles are in
                var rowsA = snapshot.Section("ROWS");
                var rowsB = again.Section("ROWS");
                int first = Enumerable.Range(0, Math.Min(rowsA.Length, rowsB.Length)).FirstOrDefault(i => rowsA[i] != rowsB[i], -1);
                output.WriteLine($"{set} level {number}: ROWS {rowsA.Length} / {rowsB.Length} bytes, first difference at {first}");
                output.WriteLine($"{set} level {number}: load {loadMs:0} ms, fighters {world.Combat.Fighters.Count}, particles {world.Combat.Particles.Particles.Count}, capture {captureMs:0.0} ms, {bytes.Length / 1024} KB (slice owners only), new world {ctorMs:0} ms, restore total {restoreMs:0} ms");
            }
        }
    }
}
