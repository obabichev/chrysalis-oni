using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The levels' save-point branches on a box world (R-BslSave; bsl.md §8.2, §14).</summary>
public class SavePointRealDataTests(ITestOutputHelper output)
{
    private static (LevelWorld World, List<string> Log) World(LevelData level, int savePoint, ICheckpointStore? store = null)
    {
        var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, floor, floor,
            new LevelWorldOptions { SavePoint = savePoint, ScriptSavePoints = true, Checkpoints = store ?? new MemoryCheckpointStore() });
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_at_save_point_5_spawns_its_enemies_restores_shows_the_splash_and_starts_the_countdown_7_ticks_later()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var store = new MemoryCheckpointStore();
            var at = level.Player!.Placement.Position + new Vector3(10, 0, 0);
            store.Put(new Checkpoint(1, 5, at, 1, 150, 0, 0, 3, 0, 2, 0, 0, false, 0, new[] { new WeaponSlot("w1_tap", 5) }, false));
            var (world, _) = World(level, 5, store);
            foreach (var name in new[] { "WH_Thug_A", "WH_Striker_B", "WH_Striker_C", "WH_Striker_D" })
                Assert.True(world.Characters.Find(BslValue.Of(name)) is { Fighter.Alive: true }, name);
            Assert.All(world.Doors.WithId(48), d => Assert.True(d.Locked));
            Assert.Equal(0, world.Text.RestoredAt);
            Assert.Equal(at, world.Player!.Position);
            Assert.Equal(150, world.Player.Health);
            Assert.Equal(("w1_tap", 5), (world.Player.Weapon?.Class.Name, world.Player.Weapon?.Magazine));
            Assert.Equal((ModalKind.Splash, "warehouse_splash_screen"), (world.Modal?.Kind, world.Modal?.Texture));
            world.DismissModal();
            for (int i = 0; i < 7; i++) world.Step();
            Assert.Null(world.Flow.TimerTicksLeft);
            world.Step();   // tick 7: train_timer
            Assert.Equal((10800, "OutroLose"), (world.Flow.TimerTicksLeft, world.Flow.TimerFunction));
            Assert.Equal(0, world.Log.Errors);
            output.WriteLine($"{set} L1 point 5: countdown {world.Flow.TimerTicksLeft} ticks to {world.Flow.TimerFunction} from tick 7");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2_runs_its_intro_at_save_point_0_and_at_1_sets_the_first_objective_after_30_ticks()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            var (start, _) = World(level, 0);
            for (int i = 0; i < 60 && !start.Cutscene.InCutscene; i++) start.Step();
            Assert.True(start.Cutscene.InCutscene);
            output.WriteLine($"{set} L2 point 0: in the intro's cutscene at tick {start.Tick - 1}");

            var (resumed, log) = World(level, 1);
            Assert.Null(resumed.Text.Objective);
            for (int i = 0; i < 30; i++) resumed.Step();
            Assert.Null(resumed.Text.Objective);
            for (int i = 0; i < 570; i++) resumed.Step();
            Assert.Contains("set_objective1 30", log);
            Assert.Equal(1, resumed.Text.Objective);
            Assert.False(resumed.Cutscene.InCutscene);
            Assert.False(resumed.Text.ObjectivePromptVisible);   // within 300 ticks of restore_game: silent
            Assert.Equal(0, resumed.Log.Errors);
        }
    }
}
