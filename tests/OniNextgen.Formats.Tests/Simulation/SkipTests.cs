using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The skip: its scope, its run and where it stops (R-SKIP-SCOPE, R-SKIP-RUN, R-SKIP-SOUND; spec §7.22; Review Focus 3).</summary>
public class SkipTests
{
    /// <summary>
    /// The player, <c>thug</c> (Syndicate, at (0, 0, 20)), the film <c>walk</c>, the camera spots <c>A</c> and <c>B</c>,
    /// the dialogue lines and music of <see cref="DialogueTests.Library"/>, the text of <see cref="TextStateTests.Text"/>
    /// and a <c>test_lose</c> command that loses the level. <c>main</c> runs <paramref name="main"/>; <c>dprint</c> lines
    /// with their tick. Started.
    /// </summary>
    private static (LevelWorld World, List<string> Log) World(string main)
    {
        var thug = SpawnTests.Placement(2, "thug") with { Position = new Vector3(0, 0, 20) };
        var objects = LevelWorlds.Objects(films: new[] { FilmPlayerTests.Walk() }, animations: new[]
        {
            CameraDirectorTests.Spot("A", new Vector3(0, 20, 0)), CameraDirectorTests.Spot("B", new Vector3(100, 20, 40)),
        });
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\nai2_spawn thug\n{main}\n}}" },
            placements: new[] { LevelWorlds.Player(), thug }, objects: objects, sounds: DialogueTests.Library(), text: TextStateTests.Text()));
        world.Commands.Register("test_lose", "", _ =>
        {
            world.Outcome = LevelOutcome.Lost;
            return CommandResult.Done();
        });
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    /// <summary>Runs to tick <paramref name="tick"/>, asks for the skip and skips with no budget limit; returns the ticks skipped.</summary>
    private static int SkipAt(LevelWorld world, int tick)
    {
        Run(world, tick - world.Tick);
        Assert.True(world.Cutscene.CanSkip);
        Assert.True(world.Cutscene.RequestSkip());
        return world.RunSkip(() => true);
    }

    /// <summary>
    /// A cutscene with music, a portrait, a film, a cut and a 200-tick move, two blocking dialogue lines, a pause, an
    /// impulse, a camera wait and a text console at its end (all our own synthetic data).
    /// </summary>
    private const string Span =
        "sleep 5\nbegin_cutscene\nsound_music_start mus_x\ncinematic_start(KONnametag, 180, 180, 19, 7, 20, false)\n" +
        "playback thug walk\ncm_interpolate A 0\ncm_interpolate_block B 200\nsound_dialog_play_block a\ndprint(\"a\")\n" +
        "sound_dialog_play_block c\ndprint(\"c\")\nsound_dialog_play_block pause\ndprint(\"lines\")\nsound_impulse_play bang\n" +
        "cm_wait\ndprint(\"camera\")\ntext_console level_1a\ndprint(\"read\")\nend_cutscene";

    [Fact]
    public void A_skipped_cutscene_ends_in_the_state_it_would_have_played_to()
    {
        var (played, playedLog) = World(Span);
        while (played.Modal is null) played.Step();

        var (skipped, skippedLog) = World(Span);
        Run(skipped, 40);
        var cues = new List<SoundCue>();
        Assert.True(skipped.Cutscene.RequestSkip());
        Assert.True(skipped.Cutscene.Skipping);
        Assert.True(skipped.Sound.Silent);
        int ran = skipped.RunSkip(() =>
        {
            cues.AddRange(skipped.Sound.Cues);
            return true;
        });
        cues.AddRange(skipped.Sound.Cues);

        // It stops exactly at the console, in the played state.
        Assert.Equal("modal", skipped.Cutscene.SkipStoppedBy);
        Assert.False(skipped.Cutscene.Skipping);
        Assert.False(skipped.Sound.Silent);
        Assert.Equal(played.Tick, skipped.Tick);
        Assert.Equal(played.Tick - 40, ran);
        Assert.Equal(ModalKind.TextConsole, skipped.Modal?.Kind);
        Assert.Equal(played.StateHash(), skipped.StateHash());
        Assert.Equal(playedLog, skippedLog);   // the dialogue blocks resolve at the same ticks
        Assert.Equal(new[] { "a 6", "c 106", "lines 206", "camera 206" }, playedLog);
        // Nothing of the skipped span is heard or read; the right music plays on; the portrait is where it would be.
        Assert.NotEmpty(cues);
        Assert.All(cues, c => Assert.True(c.Silent, $"{c.Kind} {c.Name} at {c.Tick} is not silent"));
        Assert.Contains(cues, c => c.Kind == SoundCueKind.Impulse && c.Name == "bang");
        Assert.Null(skipped.Text.Subtitle);
        Assert.Equal(played.Sound.Ambients, skipped.Sound.Ambients);
        Assert.Equal("mus_x", Assert.Single(skipped.Sound.Ambients).Name);
        Assert.Equal(played.Cutscene.Inserts, skipped.Cutscene.Inserts);
        Assert.Equal(played.Camera.Pose, skipped.Camera.Pose);

        // After the console both go on alike.
        played.DismissModal();
        skipped.DismissModal();
        Run(played, 10);
        Run(skipped, 10);
        Assert.Equal(played.StateHash(), skipped.StateHash());
        Assert.Equal(playedLog, skippedLog);
        Assert.False(skipped.Cutscene.InCutscene);
    }

    [Fact]
    public void The_skip_is_offered_inside_a_cutscene_after_its_first_30_ticks()
    {
        var (world, _) = World("sleep 5\nbegin_cutscene\nsleep 100\nend_cutscene");
        Run(world, 5);
        Assert.False(world.Cutscene.CanSkip);
        Assert.False(world.Cutscene.RequestSkip());
        Run(world, 1);   // tick 5: the cutscene begins
        Assert.False(world.Cutscene.CanSkip);
        Run(world, 28);   // ticks 5–33
        Assert.False(world.Cutscene.CanSkip);
        Run(world, 1);   // ticks 5–34 were its first 30
        Assert.True(world.Cutscene.CanSkip);
        Assert.True(world.Cutscene.RequestSkip());
        Assert.Equal(71, world.RunSkip(() => true));   // ticks 35–105
        Assert.Equal("end_cutscene", world.Cutscene.SkipStoppedBy);
        Assert.Equal(106, world.Tick);
        Assert.False(world.Cutscene.CanSkip);
    }

    [Fact]
    public void An_input_0_shot_sequence_is_skippable_and_stops_when_the_camera_returns_to_follow()
    {
        var (world, _) = World("sleep 5\ninput 0\ncm_interpolate A 0\nsleep 100\ncm_reset\nsleep 50\ninput 1");
        Run(world, 34);
        Assert.False(world.Cutscene.CanSkip);
        Assert.Equal(71, SkipAt(world, 35));
        Assert.Equal("camera", world.Cutscene.SkipStoppedBy);
        Assert.Equal(106, world.Tick);
        Assert.False(world.Cutscene.CanSkip);   // input is still off, but the camera follows her
    }

    [Fact]
    public void An_input_0_sequence_stops_at_input_1()
    {
        var (world, _) = World("sleep 5\ninput 0\ncm_interpolate A 0\nsleep 100\ninput 1\nsleep 20\ncm_reset");
        SkipAt(world, 40);
        Assert.Equal("input", world.Cutscene.SkipStoppedBy);
        Assert.Equal(106, world.Tick);
    }

    [Fact]
    public void A_letterbox_0_ends_the_skip_of_a_cutscene_that_never_ends()
    {
        var (world, _) = World("sleep 5\nbegin_cutscene\nsleep 100\nletterbox 0\nsleep 100\ndprint(\"later\")");
        SkipAt(world, 40);
        Assert.Equal("letterbox 0", world.Cutscene.SkipStoppedBy);
        Assert.Equal(106, world.Tick);
        Assert.True(world.Cutscene.InCutscene);
    }

    [Fact]
    public void The_skip_stops_at_the_level_end_and_at_her_death()
    {
        var (lost, _) = World("sleep 5\nbegin_cutscene\nsleep 60\ntest_lose\nsleep 100\nend_cutscene");
        SkipAt(lost, 40);
        Assert.Equal("lose", lost.Cutscene.SkipStoppedBy);
        Assert.Equal(66, lost.Tick);

        var (dead, _) = World("sleep 5\nbegin_cutscene\nsleep 60\nchr_set_health konoko 0\nsleep 100\nend_cutscene");
        SkipAt(dead, 40);
        Assert.Equal("death", dead.Cutscene.SkipStoppedBy);
        Assert.Equal(66, dead.Tick);
    }

    [Fact]
    public void The_skip_runs_only_while_the_budget_lasts()
    {
        var (world, _) = World("sleep 5\nbegin_cutscene\nsleep 100\nend_cutscene");
        Run(world, 40);
        Assert.True(world.Cutscene.RequestSkip());
        Assert.False(world.Cutscene.CanSkip);   // already skipping
        int budget = 0;
        Assert.Equal(10, world.RunSkip(() => budget++ < 10));
        Assert.True(world.Cutscene.Skipping);
        Assert.Equal(50, world.Tick);
        Assert.Equal(56, world.RunSkip(() => true));
        Assert.False(world.Cutscene.Skipping);
        Assert.Equal(0, world.RunSkip(() => true));
    }
}
