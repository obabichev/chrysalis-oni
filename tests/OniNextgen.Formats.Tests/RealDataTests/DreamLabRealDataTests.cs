using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Level 13 (dream_lab), both sets (play-through 5): the countdown the four <c>mini_strike</c> strikers' deaths start
/// (R-BigHead).
/// </summary>
public class DreamLabRealDataTests(ITestOutputHelper output)
{
    private const int Level = 13;

    /// <summary>The level from its start, on a flat floor at <paramref name="floor"/>, its intro played out.</summary>
    private static LevelWorld World(LevelData level, float floor)
    {
        var ground = BoxCollisionWorld.Flat(floor);
        var world = new LevelWorld(level, ground, ground, new LevelWorldOptions { AutoDismissModals = true });
        world.Start();
        for (int i = 0; i < 1200; i++) world.Step();
        return world;
    }

    /// <summary>
    /// The timer is the level's big-head joke: each striker's death script counts <c>bighead_counter</c> down from 4, the
    /// last one runs <c>big_head</c> (sleep 200, <c>chr_big_head = 1</c>, <c>timer_start 120 small_head</c>), and
    /// <c>small_head</c> clears the flag when the 120 seconds are up; nothing stops the timer earlier [L]. The heads were
    /// never drawn big, so the countdown seemed to do nothing.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Killing_the_four_strikers_gives_everyone_a_big_head_for_the_120_seconds_of_the_timer()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, Level, Armory.Load(data));
            var world = World(level, 0);
            Assert.True(world.Scripts.Execute("mini_strike").Ok, set);
            foreach (var name in new[] { "mini_strike_1", "mini_strike_2", "mini_strike_3", "mini_strike_4" })
            {
                Assert.Equal(1, world.HeadScale);
                Assert.True(world.Scripts.Execute($"chr_set_health {name} 0").Ok, $"{set} {name}");
                for (int i = 0; i < 5; i++) world.Step();
            }
            for (int i = 0; i < 200; i++) world.Step();
            Assert.Equal(4, world.HeadScale);
            Assert.Equal("small_head", world.Flow.TimerFunction);
            Assert.InRange(world.Flow.TimerTicksLeft ?? 0, 120 * 60 - 10, 120 * 60);
            for (int i = 0; i < 120 * 60; i++) world.Step();
            Assert.Equal(1, world.HeadScale);
            output.WriteLine($"{set}: big heads for 120 s, then small_head");
        }
    }
}
