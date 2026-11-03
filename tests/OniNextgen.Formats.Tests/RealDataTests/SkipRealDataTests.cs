using System.Diagnostics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Skipping the cutscenes of levels 1 and 2 on a box world ends in the played state (R-SKIP-RUN; Review Focus 3).</summary>
public class SkipRealDataTests(ITestOutputHelper output)
{
    /// <summary>The level with its scripts at <paramref name="savePoint"/> on a flat floor at the player's height, modal screens dismissed; started.</summary>
    private static LevelWorld World(LevelData level, int savePoint)
    {
        var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { SavePoint = savePoint, AutoDismissModals = true, Combat = new CombatSettings { FallDamage = false } });
        world.Start();
        return world;
    }

    /// <summary>Steps until <paramref name="done"/> holds (at most <paramref name="limit"/> ticks).</summary>
    private static void RunUntil(LevelWorld world, Func<bool> done, int limit = 20000)
    {
        for (int i = 0; i < limit && !done(); i++) world.Step();
        Assert.True(done(), $"not reached by tick {world.Tick}");
    }

    /// <summary>
    /// Plays the level from <paramref name="savePoint"/> to the end of its first cutscene (<paramref name="ended"/>), then
    /// replays it, skipping from 40 ticks into the cutscene; returns both worlds and the skip's tick count and time.
    /// </summary>
    private (LevelWorld Played, LevelWorld Skipped, int Ticks, double Seconds) PlayAndSkip(LevelData level, int savePoint, Func<LevelWorld, bool> ended)
    {
        var played = World(level, savePoint);
        RunUntil(played, () => played.Cutscene.InCutscene);
        int begin = played.Tick;
        RunUntil(played, () => ended(played));

        var skipped = World(level, savePoint);
        RunUntil(skipped, () => skipped.Tick == begin + 40);
        Assert.True(skipped.Cutscene.RequestSkip());
        var clock = Stopwatch.StartNew();
        int ticks = skipped.RunSkip(() => true);
        return (played, skipped, ticks, clock.Elapsed.TotalSeconds);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2s_intro_skipped_ends_at_its_end_cutscene_in_the_played_state()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            var (played, skipped, ticks, seconds) = PlayAndSkip(level, 0, w => !w.Cutscene.InCutscene);
            Assert.Equal("end_cutscene", skipped.Cutscene.SkipStoppedBy);
            Assert.Equal(played.Tick, skipped.Tick);
            Assert.Equal(played.StateHash(), skipped.StateHash());
            Assert.Equal(0, skipped.Log.Errors);
            output.WriteLine($"{set} L2 intro: skipped {ticks} ticks to tick {skipped.Tick} in {seconds * 1000:F0} ms ({ticks / seconds:F0} ticks/s)");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1s_swing_cutscene_skip_stops_at_its_letterbox_0()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var (played, skipped, ticks, seconds) = PlayAndSkip(level, 1, w => !w.Cutscene.LetterboxOn);
            Assert.Equal("letterbox 0", skipped.Cutscene.SkipStoppedBy);
            Assert.True(skipped.Cutscene.InCutscene);   // swing_cutscene never calls end_cutscene
            Assert.Equal(played.Tick, skipped.Tick);
            Assert.Equal(played.StateHash(), skipped.StateHash());
            Assert.Equal(0, skipped.Log.Errors);
            output.WriteLine($"{set} L1 swing_cutscene: skipped {ticks} ticks to tick {skipped.Tick} in {seconds * 1000:F0} ms ({ticks / seconds:F0} ticks/s)");
        }
    }
}
