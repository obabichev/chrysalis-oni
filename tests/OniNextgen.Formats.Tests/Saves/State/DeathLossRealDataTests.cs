using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Task 12, from Task 11's concern: her death ends a story level only through the level's own die script (<c>you_lose</c>), so a
/// level without one would never fade and never restore. And the death-loop guard (<c>RestoreChoice.BadRestore</c>) assumes the
/// loss comes 480 ticks after her death. Each level of both sets, on a flat floor, killed at tick 300 (or from her own death if the
/// level kills her first): the delay is printed.
/// </summary>
public class DeathLossRealDataTests(ITestOutputHelper output)
{
    private static readonly int[] Levels = { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 };

    /// <summary>Longer than any die script waits: past it the level is taken never to lose.</summary>
    private const int Patience = 3000;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_is_lost_after_her_death()
    {
        var never = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in Levels.Where(data.LevelNumbers.Contains))
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
                world.Start();
                // Killed at tick 300, unless the level kills her first on its flat floor (then from that death).
                var her = world.Player!;
                while (her.Alive && world.Tick < 300) TwinRun.Steps(world, 1);
                string how = her.Alive ? "killed" : "died";
                Assert.Equal(LevelOutcome.Playing, world.Outcome);
                if (her.Alive) her.SetHealth(0);
                int died = world.Tick;
                while (world.Outcome == LevelOutcome.Playing && world.Tick - died < Patience) TwinRun.Steps(world, 1);
                string delay = world.Outcome == LevelOutcome.Lost ? (world.Tick - died).ToString() : "never";
                output.WriteLine($"death-loss {set} level {number}: {how} at {died}, lost after {delay} ticks");
                if (world.Outcome != LevelOutcome.Lost) never.Add($"{set} {number}");
            }
        }
        Assert.True(never.Count == 0, $"never lost after her death: {string.Join(", ", never)}");
    }
}
