using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Task 7's end: every owner is saved, so a real level with its real scripts, classes, profiles and guns runs on from a save (spec §8.4).</summary>
public class AiStateRealDataTests(ITestOutputHelper output)
{
    /// <summary>A level's story characters all spawned on a flat floor at the player's height, every hostile one sent at Konoko; she is made to last and stands still.</summary>
    private static LevelWorld Fight(LevelData level, BoxCollisionWorld collision)
    {
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true });
        world.Start();
        foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
        world.Player!.SetHealth(100_000);
        foreach (var (c, _) in world.Ai.Ais.ToList())
            world.Scripts.Execute($"ai2_attack {c.Name} 0");
        return world;
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_scripted_fight_on_a_real_level_runs_on_from_a_save()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 8, 12 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                float y = level.Player!.Placement.Position.Y;
                var world = Fight(level, BoxCollisionWorld.Flat(y));
                var fresh = () => new LevelWorld(level, BoxCollisionWorld.Flat(y), BoxCollisionWorld.Flat(y), new LevelWorldOptions { AutoDismissModals = true });
                int ais = world.Ai.Ais.Count();
                TwinRun.Check(world, fresh, windows: 3, ticks: 400, maxGap: 300);
                int shots = world.Ai.Ais.Sum(a => a.Brain.ShotsFired), fighting = world.Ai.Ais.Count(a => a.Brain.Fighting);
                var bytes = world.Capture("test").ToBytes();
                output.WriteLine($"{set} level {number}: {ais} AIs, tick {world.Tick}, {fighting} fighting, {shots} shots, {world.Combat.Hits.Count} hits this tick, {world.GhostsNow().Count()} ghosts, {bytes.Length / 1024} KB: twin agreed");
                Assert.True(ais > 0);
            }
        }
    }
}
