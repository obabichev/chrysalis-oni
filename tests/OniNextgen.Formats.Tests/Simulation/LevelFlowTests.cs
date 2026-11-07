using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Winning, losing, the countdown and retries (bsl.md §6, §8; spec §7.17, §7.31; Review Focus 2).</summary>
public class LevelFlowTests
{
    private static (LevelWorld World, List<string> Log) World(string main, string functions = "", CharacterScripts? playerScripts = null)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}\n{functions}" },
            placements: new[] { LevelWorlds.Player(playerScripts) }, sounds: CheckpointTests.Sounds(), gameSounds: CheckpointTests.GameSounds()));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void Her_die_script_shaped_like_you_lose_loses_the_level_480_ticks_after_her_death()
    {
        var (world, _) = World("sleep 1\nchr_set_health konoko 0",
            "func void you_lose(string ai_name)\n{\nsleep 240\nfade_out 0 0 0 180\nsleep 240\nlose\n}",
            CharacterScripts.None with { Die = "you_lose" });
        Run(world, 2);   // she dies on tick 1
        Assert.False(world.Player!.Alive);
        Run(world, 479);   // tick 480
        Assert.Equal(LevelOutcome.Playing, world.Outcome);
        Assert.Equal(1f, world.Cutscene.Fade.Alpha);
        Run(world, 1);   // tick 481 = death + 480
        Assert.Equal(LevelOutcome.Lost, world.Outcome);
    }

    [Fact]
    public void Win_and_lose_end_the_level_once()
    {
        var (won, _) = World("sleep 2\nwin\nlose");
        Run(won, 3);
        Assert.Equal(LevelOutcome.Won, won.Outcome);
        var (lost, _) = World("lose\nwin");
        Assert.Equal(LevelOutcome.Lost, lost.Outcome);
    }

    [Fact]
    public void The_countdown_ticks_each_second_runs_its_function_in_the_timer_phase_and_shows_zero_for_5_seconds()
    {
        var (world, log) = World("sleep 10\ntimer_start 180 boom", "func void boom(void)\n{\ndprint(\"boom\")\n}");
        var ticks = new List<int>();
        Run(world, 11);
        Assert.Equal(10800, world.Flow.TimerTicksLeft);
        Assert.Equal("boom", world.Flow.TimerFunction);
        while (world.Tick <= 10810)
        {
            world.Step();
            ticks.AddRange(world.Sound.Cues.Where(c => c.Name == "tick_snd").Select(c => c.Tick));
            if (world.Tick == 12) Assert.Equal(10799, world.Flow.TimerTicksLeft);
        }
        Assert.Equal(new[] { "boom 10810" }, log);   // issued on tick 10: 10,800 ticks later, before the scripts run
        Assert.Equal(170, ticks.Count);   // every whole second from 180 s down to 11 s
        Assert.Equal(11, ticks[0]);
        Assert.Equal(0, world.Flow.TimerTicksLeft);
        Run(world, LevelFlow.ExpiredTimerTicks - 1);
        Assert.Equal(0, world.Flow.TimerTicksLeft);
        Run(world, 1);
        Assert.Null(world.Flow.TimerTicksLeft);
    }

    [Fact]
    public void Timer_stop_ends_a_running_countdown_with_the_success_sound()
    {
        var (world, log) = World("timer_start 2 boom\nsleep 30\ntimer_stop", "func void boom(void)\n{\ndprint(\"boom\")\n}");
        Run(world, 31);
        Assert.Null(world.Flow.TimerTicksLeft);
        Assert.Contains(world.Sound.Cues, c => c.Name == "success_snd");
        Run(world, 200);
        Assert.Empty(log);
    }

    [Fact]
    public void A_countdown_whose_function_is_missing_warns()
    {
        var (world, _) = World("timer_start 0.1 nowhere");
        Run(world, 7);
        Assert.Equal(1, world.Log.MissingObjects.GetValueOrDefault("function nowhere"));
        Assert.Equal(0, world.Log.Errors);
    }

    /// <summary>
    /// A level whose main branches on <c>save_point</c>: at 0 the player walks, saves point 1 at tick 30 and then starts
    /// everything that can be pending (a sleeping and a stalled task, a film, a camera move, a queued dialogue line, a
    /// music fade, the countdown, a cutscene); at 1 it restores and goes on alike.
    /// </summary>
    private static LevelData RetryLevel()
    {
        var thug = SpawnTests.Placement(2, "thug") with { Position = new Vector3(0, 0, 60) };
        const string Bsl = """
            var int stage = 0;
            func void main(void)
            {
                ai2_spawn thug
                if (save_point eq 1)
                {
                    restore_game
                    dprint("restored")
                }
                fork busy
                if (save_point eq 0)
                {
                    sleep 30
                    save_game 1 autosave
                }
                sleep 5
                pending
            }
            func void busy(void)
            {
                sleep 1000
                stage = 1
            }
            func void staller(void)
            {
                sound_dialog_play_block c
                dprint("c started")
                cm_wait
                dprint("camera free")
            }
            func void pending(void)
            {
                playback thug walk
                cm_interpolate A 0
                cm_interpolate_block B 300
                sound_dialog_play a
                fork staller
                sound_music_start mus_x
                sound_music_volume mus_x 0.2 5
                timer_start 30 boom
                begin_cutscene
                sleep 200
                text_console level_1a
                end_cutscene
            }
            func void boom(void)
            {
                dprint("boom")
            }
            """;
        var objects = LevelWorlds.Objects(films: new[] { FilmPlayerTests.Walk() }, animations: new[]
        {
            CameraDirectorTests.Spot("A", new Vector3(0, 20, 0)), CameraDirectorTests.Spot("B", new Vector3(100, 20, 40)),
        });
        return LevelWorlds.Data(new[] { Bsl }, placements: new[] { LevelWorlds.Player(), thug }, objects: objects,
            sounds: DialogueTests.Library(), text: TextStateTests.Text(), armory: CheckpointTests.Pistols);
    }

    private static LevelWorld Retry(LevelData data, ICheckpointStore store)
    {
        var world = LevelWorlds.World(data, new LevelWorldOptions { SavePoint = 1, ScriptSavePoints = true, Checkpoints = store });
        world.Start();
        return world;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Retry_while_everything_is_pending_equals_a_fresh_load_at_that_save_point(bool skipping)
    {
        // The first run: she walks, the level saves point 1, then everything is left pending.
        var data = RetryLevel();
        var store = new MemoryCheckpointStore();
        var first = LevelWorlds.World(data, new LevelWorldOptions { ScriptSavePoints = true, Checkpoints = store });
        first.Start();
        first.Player!.Arm(new Weapon(CheckpointTests.Pistols.Find("pistol")!, 6));
        first.PlayerBrain.Input = new PlayerInput(1, 0, 0);
        for (int i = 0; i < 31; i++) first.Step();
        first.PlayerBrain.Input = new PlayerInput(0, 0, 0);
        var saved = store.Get(1, 1)!;
        Assert.Equal("pistol", Assert.Single(saved.Weapons).Class);
        Assert.True(saved.Position.Length() > 1);   // she walked
        for (int i = 0; i < 80; i++) first.Step();   // tick 110: the cutscene is 74 ticks old
        Assert.True(first.Cutscene.InCutscene);
        Assert.True(first.Camera.Busy);
        Assert.True(first.Sound.DialoguePlaying);
        Assert.NotNull(first.Flow.TimerTicksLeft);
        Assert.Contains(first.Scripts.Tasks, t => t.Function == "staller");
        if (skipping)
        {
            Assert.True(first.Cutscene.RequestSkip());
            int budget = 0;
            first.RunSkip(() => budget++ < 20);
            Assert.True(first.Cutscene.Skipping);
        }
        else
        {
            while (first.Modal is null) first.Step();
        }

        // Retry from the latest save point with the same level data, and a fresh load from a copy of the file.
        int point = store.Latest(1)!.Value;
        Assert.Equal(1, point);
        var retry = Retry(data, store);
        var fresh = Retry(RetryLevel(), CheckpointTests.Copy(store));
        Assert.Equal(saved.Position, retry.Player!.Position);
        Assert.Equal(6, retry.Player.Weapon?.Magazine);
        Assert.Null(retry.Modal);
        Assert.False(retry.Cutscene.Skipping);
        Assert.Null(retry.Flow.TimerTicksLeft);
        Assert.DoesNotContain(retry.Scripts.Tasks, t => t.Function is "staller" or "pending");
        Assert.Empty(retry.Sound.Ambients);
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 400; i++)
        {
            if (first.Modal is not null) first.DismissModal();
            if (first.Cutscene.Skipping) first.RunSkip(() => true);
            first.Step();   // the old world goes on beside the retry: nothing of it reaches the new one
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Equal(0, retry.Log.Errors);
    }

    /// <summary>A world whose <c>main</c> saves point 2 (with the autosave message), as a level's script does, over <paramref name="store"/>.</summary>
    private static LevelWorld Saving(bool scriptSavePoints, MemoryCheckpointStore store, string main = "sleep 3\nsave_game 2 autosave")
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
                sounds: CheckpointTests.Sounds(), gameSounds: CheckpointTests.GameSounds()),
            new LevelWorldOptions { ScriptSavePoints = scriptSavePoints, Checkpoints = store });
        world.Start();
        Run(world, 5);
        return world;
    }

    [Fact]
    public void In_play_save_game_means_autosave_here_and_save_point_stays_0()
    {
        // Spec §7: no continue, no save point; the host autosaves at the first safe tick and a menu run counts the save.
        var store = new MemoryCheckpointStore();
        var world = Saving(scriptSavePoints: false, store);
        Assert.True(world.Flow.SaveDue);
        Assert.Equal(1, world.Flow.SavesMade);
        Assert.Equal(0, world.Variables["save_point"].Int);
        Assert.Null(world.Flow.Continue);
        Assert.Empty(store.All);
        Assert.Null(store.Latest(1));
        Assert.True(world.Flow.TakeSaveDue());
        Assert.False(world.Flow.SaveDue);
        Assert.Equal(1, world.Flow.SavesMade);   // taking the due leaves the count
        world.Scripts.Execute("save_game 3");
        Assert.Equal(2, world.Flow.SavesMade);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void For_the_checks_save_game_still_stores_a_continue()
    {
        // --from-save, --drive, --fights, --saves: the original's continue and save_point, as before Task 13.
        var store = new MemoryCheckpointStore();
        var world = Saving(scriptSavePoints: true, store);
        Assert.True(world.Flow.SaveDue);
        Assert.Equal(1, world.Flow.SavesMade);
        Assert.Equal(2, world.Variables["save_point"].Int);
        Assert.NotNull(world.Flow.Continue);
        Assert.Equal(2, world.Flow.Continue!.SavePoint);
        Assert.Same(world.Flow.Continue, store.Get(1, 2));
        Assert.Equal(2, store.Latest(1));
        // The next world entered at that point starts with it.
        var retry = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\n}" }),
            new LevelWorldOptions { SavePoint = 2, ScriptSavePoints = true, Checkpoints = store });
        Assert.Equal(store.Get(1, 2), retry.Flow.Continue);
    }

    [Fact]
    public void The_griffin_flag_outlives_the_level_in_the_slot()
    {
        // Spec issue 8: killed_griffen in one world (level 18), did_kill_griffen in another (level 19) over the same story flags,
        // with no save point stored in either: the flags are not continues.
        var flags = new MemoryCheckpointStore();
        var checkpoints = new MemoryCheckpointStore();
        LevelWorld Start(string main)
        {
            var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"var int k = 7;\nfunc void main(void)\n{{\n{main}\n}}" }),
                new LevelWorldOptions { StoryFlags = flags, Checkpoints = checkpoints });
            world.Start();
            return world;
        }
        var level18 = Start("killed_griffen 1");
        Assert.Equal(1, flags.StoryFlag(LevelFlow.GriffinFlag));
        var level19 = Start("k = did_kill_griffen()");
        Assert.True(level19.Scripts.TryGetGlobal("k", out var k));
        Assert.Equal(1, k.Int);
        Assert.Empty(checkpoints.All);
        Assert.Empty(checkpoints.StoryFlags);   // not in the continues' store
        Assert.Equal(0, level18.Log.Errors + level19.Log.Errors);
    }
}
