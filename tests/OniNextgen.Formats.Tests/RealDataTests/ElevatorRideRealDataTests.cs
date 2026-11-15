using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// R-EnvAnimHold on the real data, both sets (play-through, AE level 9: "after the elevator cutscene, where we watch the
/// friend being mistreated, the game returns to the start of the level"). Level 9's <c>Muro</c> sets <c>chr_nocollision 0 1</c>,
/// rides Konoko down the shaft on <c>Elev1KonBox01</c> (401 frames, to some 850 units) and then shows Muro and Shinatama
/// for some 1300 ticks before <c>Elev1KonBox02</c> takes her on. Let go at the first ride's end, she fell down the empty
/// shaft (the elevator object has no collision here) and the landing killed her in the cutscene.
/// </summary>
public class ElevatorRideRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_9s_first_elevator_ride_leaves_her_alive_where_the_scripts_take_her_on()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 9, Armory.Load(data));
            // The level's floor where she starts (east of x 0, at 1140) and the landing at the second ride's end (747.9, under the
            // shaft at x −2315); nothing between: the real shaft is empty down to 216.
            var collision = new BoxCollisionWorld()
                .Add(new Vector3(0, 1130, -3000), new Vector3(3000, 1140, 3000))
                .Add(new Vector3(-2400, 737.93164f, -650), new Vector3(-2250, 747.93164f, -480));
            // From save point 1: main forks the intro only at the level's start.
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { SavePoint = 1, AutoDismissModals = true });
            world.Start();
            var her = world.Player!;
            for (int i = 0; i < 60; i++) world.Step();
            Assert.False(world.Cutscene.InCutscene);
            int begin = world.Tick;
            Assert.True(world.Scripts.Execute("Muro").Ok);
            float lowest = float.MaxValue;
            int health = her.Health;
            for (int i = 0; i < 2700 && world.Cutscene.InCutscene; i++)
            {
                world.Step();
                lowest = MathF.Min(lowest, her.Position.Y);
            }
            output.WriteLine($"{set}: Muro from tick {begin} to {world.Tick}, lowest {lowest:0}, ends at {her.Position}, health {her.Health}");
            Assert.False(world.Cutscene.InCutscene);
            Assert.True(her.Alive, $"{set}: she died in the cutscene");
            Assert.Equal(health, her.Health);
            Assert.InRange(lowest, 740, 1200);   // the second ride's end (Elev1KonBox02, 747.9), never under it
            Assert.Equal(747.93f, her.Position.Y, 1);
            Assert.Equal(0, world.Log.Errors);
        }
    }
}
