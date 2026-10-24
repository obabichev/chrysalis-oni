using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Movies replays a level's opening until <see cref="OpeningWatch"/> says it is over (the ruling "Movies"): measured on
/// levels 1 and 2 of both data sets, played on a flat floor with the scripts from save point 0 as Play's movie session
/// does (Normal, modal screens dismissed).
/// </summary>
public class MovieRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_openings_end_when_her_control_returns()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, endsAt) in new[] { (1, 1309), (2, set == "ae" ? 4667 : 4665) })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { SavePoint = 0, AutoDismissModals = true });
                world.Start();
                var watch = new OpeningWatch();
                while (!watch.Update(new OpeningState(world.Tick, world.Cutscene.InCutscene, world.Cutscene.LetterboxOn,
                           world.InputLock.InputEnabled, world.Camera.Mode == CameraMode.Follow, world.Outcome == LevelOutcome.Playing)))
                    world.Step();
                output.WriteLine($"{set} level {number}: the opening ended at tick {world.Tick} ({watch.EndedBy})");
                Assert.Equal("cutscene", watch.EndedBy);
                Assert.Equal(endsAt, world.Tick);
                Assert.Equal(0, world.Log.Errors);
            }
        }
    }
}
