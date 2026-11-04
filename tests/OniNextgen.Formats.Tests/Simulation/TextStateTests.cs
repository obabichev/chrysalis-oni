using System.Text;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Message, R-SubtitlesOn, R-TextMarkup in the world, R-TextConsole and R-BslModal (sound.md §5.2–§5.5; the ruling "Modal screens").</summary>
public class TextStateTests
{
    private static SubtitleEntry Entry(string key, string text) => new(key, Encoding.ASCII.GetBytes(text));

    private static TextPage Page(params string[] text) =>
        new(null, text.Select(t => new TextParagraph(t, 0, 0, 0, 0)).ToList(), Array.Empty<TextParagraph>());

    /// <summary>
    /// Our own synthetic text: subtitles <c>00_01_10</c> and <c>brief01</c> (a letter key), messages <c>xwelcome</c> (an
    /// orange span), <c>goto_door1</c>, <c>new_objective</c>; consoles <c>level_1a</c> (2 pages) and <c>level_1b</c>;
    /// four objective pages.
    /// </summary>
    internal static GameText Text() => new(TextEncodings.Windows1252,
        new[] { Entry("00_01_10", "Griffin: check the readings"), Entry("brief01", "Hello [c.there]") },
        new[] { Entry("xwelcome", "Welcome to [o.training]"), Entry("goto_door1", "Go to the door"), Entry("new_objective", "New objective") },
        new[] { new TextConsole("level_1a", new[] { Page("one"), Page("two") }), new TextConsole("level_1b", new[] { Page("three") }) },
        new ObjectivePages(1, new[] { Page("o1"), Page("o2"), Page("o3"), Page("o4") }));

    /// <summary>The line <c>c00_01_10griffin</c> (100 ticks) and <c>nosub</c> (40, no subtitle); the objective impulses.</summary>
    internal static SoundLibrary Sounds() => SoundLibraries.Of(
        SoundLibraries.Line("c00_01_10griffin").Concat(SoundLibraries.Line("nosub"))
            .Concat(new[] { "compass", "objective_new", "objective_prompt", "objective_complete" }
                .SelectMany(n => new SoundRecord[] { SoundLibraries.Impulse(n), SoundLibraries.Group(n, n + ".aif") })),
        ("c00_01_10griffin.aif", 100), ("nosub.aif", 40));

    /// <summary>Game settings whose objective event slots name the objective impulses.</summary>
    internal static GameSoundSources GameSounds() => new()
    {
        Placed = Array.Empty<PlacedSound>(),
        Variants = new Dictionary<string, SoundAnimationTable>(),
        VariantParents = new Dictionary<string, string?>(),
        Classes = new Dictionary<string, OnccSounds>(),
        Events = new GameEventSounds(Enumerable.Repeat("", 11).Concat(new[] { "compass", "objective_new", "objective_prompt", "objective_complete" })
            .Concat(Enumerable.Repeat("", 3)).ToArray(), Enumerable.Repeat("", 5).ToArray()),
        Ambients = Array.Empty<string>(),
        Impulses = Array.Empty<string>(),
        Issues = Array.Empty<LoadIssue>(),
    };

    /// <summary>A world whose <c>main</c> runs <paramref name="main"/>; <c>dprint</c> lines with their tick. Not started.</summary>
    internal static (LevelWorld World, List<string> Log) World(string main, string functions = "", LevelWorldOptions? options = null,
        LevelObjects? objects = null)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}\n{functions}" },
            objects: objects, sounds: Sounds(), gameSounds: GameSounds(), text: Text()), options);
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        return (world, log);
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void A_message_shows_its_text_with_colour_spans_for_its_ticks_and_fades_over_the_last_64()
    {
        var (world, _) = World("message xwelcome\nsleep 10\nmessage goto_door1 100");
        world.Start();
        var welcome = Assert.Single(world.Text.Messages);
        Assert.Equal(("xwelcome", "Welcome to training", TextArea.Message), (welcome.Key, welcome.Text, welcome.Area));
        Assert.Equal(new[] { new TextSpan("Welcome to ", null), new TextSpan("training", 'o') }, welcome.Spans);
        Assert.Equal((0, ShownText.Forever), (welcome.StartTick, welcome.EndTick));

        Run(world, 11);
        var door = world.Text.Messages[1];
        Assert.Equal(("goto_door1", 10, 110, 46), (door.Key, door.StartTick, door.EndTick, door.FadeFrom));
        Assert.Equal(1f, world.Text.Alpha(door, 46));
        Assert.Equal(0.5f, world.Text.Alpha(door, 78));
        Assert.Equal(1 / 64f, world.Text.Alpha(door, 109));
        Assert.Equal(1f, world.Text.Alpha(welcome, 100000));

        Run(world, 98);   // ticks 11…108
        Assert.Equal(2, world.Text.Messages.Count);
        world.Step();   // tick 109, its last
        Assert.Equal(new[] { "xwelcome" }, world.Text.Messages.Select(m => m.Key));
    }

    [Fact]
    public void Message_remove_fades_the_named_message_or_all_and_a_missing_name_is_a_missing_object()
    {
        var (world, _) = World("message xwelcome\nmessage goto_door1 1000\nsleep 10\nmessage_remove xwelcome\nsleep 100\n" +
                               "message xwelcome\nmessage goto_door1\nmessage_remove\nmessage nothing\nmessage cbrief01x 30");
        world.Start();
        Run(world, 11);
        var faded = world.Text.Messages[0];
        Assert.Equal(("xwelcome", 74, 10), (faded.Key, faded.EndTick, faded.FadeFrom));
        Assert.Equal(1000, world.Text.Messages[1].EndTick);
        Run(world, 100);   // to tick 110: xwelcome gone after tick 73
        Assert.Equal(new[] { "goto_door1", "xwelcome", "goto_door1", "cbrief01x" }, world.Text.Messages.Select(m => m.Key));
        Assert.All(world.Text.Messages.Take(3), m => Assert.Equal((174, 110), (m.EndTick, m.FadeFrom)));
        // The subtitle fallback: the name without its first character finds the letter key brief01.
        var fallback = world.Text.Messages[3];
        Assert.Equal(("Hello there", TextArea.Subtitle, 140), (fallback.Text, fallback.Area, fallback.EndTick));
        Assert.Equal(1, world.Log.MissingObjects["message nothing"]);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void The_message_area_keeps_the_newest_ten_and_dmsg_shows_for_600_ticks()
    {
        var (world, log) = World(string.Concat(Enumerable.Repeat("message goto_door1\n", 10)) + "dmsg(\"debug text\")");
        world.Start();
        Assert.Equal(TextState.MaxMessages, world.Text.Messages.Count);
        var debug = world.Text.Messages[^1];
        Assert.Equal(("", "debug text", 600), (debug.Key, debug.Text, debug.EndTick));
        Assert.Equal(new[] { "debug text 0" }, log);
    }

    [Fact]
    public void A_dialogue_line_shows_its_subtitle_for_its_duration_plus_60_ticks_in_the_area_the_letterbox_decides()
    {
        var (world, _) = World("sound_dialog_play c00_01_10griffin\nsleep 200\nsound_dialog_play nosub\nsleep 50\n" +
                               "sound_dialog_play c00_01_10griffin");
        world.Start();
        Assert.Null(world.Text.Subtitle);   // shown in the Presentation phase of the line's tick
        world.Step();
        var s = world.Text.Subtitle!;
        Assert.Equal(("00_01_10", "Griffin: check the readings", 0, 160, 96, TextArea.Subtitle), (s.Key, s.Text, s.StartTick, s.EndTick, s.FadeFrom, s.Area));
        Run(world, 158);   // to tick 158
        Assert.NotNull(world.Text.Subtitle);
        world.Step();   // tick 159, its last
        Assert.Null(world.Text.Subtitle);
        Run(world, 41);   // tick 200: a line without a subtitle shows nothing
        Assert.Null(world.Text.Subtitle);
        world.Letterbox = true;
        Run(world, 51);   // tick 250
        Assert.Equal((TextArea.Console, 250, 410), (world.Text.Subtitle!.Area, world.Text.Subtitle.StartTick, world.Text.Subtitle.EndTick));
    }

    [Fact]
    public void A_silent_dialogue_line_shows_no_subtitle()
    {
        var (world, _) = World("sound_dialog_play c00_01_10griffin");
        world.Sound.Silent = true;
        world.Start();
        world.Step();
        Assert.True(world.Sound.DialoguePlaying);
        Assert.Null(world.Text.Subtitle);
    }

    [Fact]
    public void Text_console_freezes_the_world_and_the_next_statement_runs_right_after_the_dismissal()
    {
        var (world, log) = World("dprint before\nsleep 5\ntext_console level_1a\ndprint after\nsleep 1\ndprint later");
        world.Start();
        Run(world, 6);
        var modal = world.Modal!;
        Assert.Equal((ModalKind.TextConsole, "level_1a", 2), (modal.Kind, modal.Name, modal.Console!.Pages.Count));
        var hash = world.StateHash();
        Run(world, 3);
        Assert.Equal((6, hash), (world.Tick, world.StateHash()));
        Assert.Equal(new[] { "before 0" }, log);
        world.DismissModal();   // the task goes on in tick 5's script time: its sleep 1 ends in tick 6
        Assert.Equal(new[] { "before 0", "after 6" }, log);
        world.Step();
        Assert.Equal(new[] { "before 0", "after 6", "later 6" }, log);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void A_second_modal_waits_for_the_first_and_a_missing_console_opens_nothing()
    {
        var (world, log) = World("fork show_a\nfork show_b\ntext_console nothing\ndprint main",
            "func void show_a(void)\n{\ntext_console level_1a\ndprint a\n}\nfunc void show_b(void)\n{\nsplash_screen wh_splash\ndprint b\n}");
        world.Start();
        Assert.Equal("level_1a", world.Modal!.Name);
        Assert.Equal(new[] { "main 0" }, log);
        Assert.Equal(1, world.Log.MissingObjects["text console nothing"]);
        world.DismissModal();
        Assert.Equal(new[] { "main 0", "a 0" }, log);
        world.Step();
        Assert.Equal((ModalKind.Splash, "wh_splash", "wh_splash"), (world.Modal!.Kind, world.Modal.Name, world.Modal.Texture));
        world.DismissModal();
        Assert.Equal(new[] { "main 0", "a 0", "b 1" }, log);
    }

    [Fact]
    public void Auto_dismissed_modals_let_the_script_go_on_at_the_next_step()
    {
        var (world, log) = World("text_console level_1b\ndprint after", options: new LevelWorldOptions { AutoDismissModals = true });
        world.Start();
        Assert.NotNull(world.Modal);
        world.Step();
        Assert.Null(world.Modal);
        Assert.Equal(new[] { "after 0" }, log);
        Assert.Equal(1, world.Tick);
    }
}
