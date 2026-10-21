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
        var world = LevelWorlds.World(data, new LevelWorldOptions { SavePoint = 1, Checkpoints = store });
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
        var store = new JsonCheckpointStore();
        var first = LevelWorlds.World(data, new LevelWorldOptions { Checkpoints = store });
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
        var fresh = Retry(RetryLevel(), JsonCheckpointStore.Parse(store.ToJson()));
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
}
