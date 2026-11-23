using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Level 10's energy sprinklers (particles.md R-EmitFirst): while the player is in trigger volume <c>zap1</c> its script
/// starts <c>zap1</c>, <c>zap2</c>, <c>zap3</c> (<c>env_arc1_e00</c>/<c>e00a</c>) for 2 s each; each sweeps arcs
/// (<c>env_arc1_p01</c>, 30–45 damage, MajorKnockdown) in a half circle onto the walkway. Their emitter's interval is
/// 5.25 s, so they fire only because a Continuous emitter switched on emits at once (playtest 3: they never struck).
/// </summary>
public class SprinklerRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_first_sprinkler_strikes_the_player_on_the_walkway_below_it()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 10, Armory.Load(data));
            // A floor under her start and one at the walkway's height (276) under the sprinklers.
            var floor = new BoxCollisionWorld()
                .Add(new Vector3(-2500, 150, 2500), new Vector3(-1000, 171, 4500))
                .Add(new Vector3(1900, 250, 1900), new Vector3(2500, 276, 3500));
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            world.Start();
            for (int i = 0; i < 700; i++) world.Step();
            for (int i = 0; i < 3000 && world.Player!.Spared?.Invoke() == true; i++) world.Step();
            var her = world.Player!;
            her.SetHealth(5000);
            // On the walkway inside zap1's volume, where zap1's sweep comes down (the real floor there is at 276).
            her.Controller.Teleport(new Vector3(2045, 276, 2869));
            int arcs = 0, hits = 0, first = -1;
            for (int t = 0; t < 240; t++)
            {
                world.Step();
                arcs = Math.Max(arcs, world.Combat.Particles.Particles.Count(p => p.Alive && p.Class.Name == "env_arc1_p01"));
                int now = world.Combat.Shots.Count(s => s.Victim == her && s.ParticleClass == "env_arc1_p01");
                if (now > 0 && first < 0) first = t;
                hits += now;
            }
            output.WriteLine($"{set}: up to {arcs} arcs at once, {hits} hits on her, the first at tick {first}, health 5000 -> {her.Health}");
            Assert.True(arcs > 0, $"{set}: no arc");
            Assert.True(hits > 0, $"{set}: no arc struck her");
            Assert.True(her.Health < 5000 - 30 * hits + 1);
        }
    }
}
