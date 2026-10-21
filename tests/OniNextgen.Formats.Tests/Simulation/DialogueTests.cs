using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using K = OniNextgen.Simulation.SoundCueKind;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Dialogue, R-DialoguePause, script ambients and music (sound.md §6.5, §10; the ruling "Audio split").</summary>
public class DialogueTests
{
    /// <summary>
    /// Lines a (100 ticks), b (40), c (100), d (60) and e (an ambient whose sample is missing: 120 ticks); music
    /// <c>mus_x</c> with in and out sounds; the impulse <c>bang</c>.
    /// </summary>
    internal static SoundLibrary Library() => SoundLibraries.Of(
        new[] { "a", "b", "c", "d", "e" }.SelectMany(SoundLibraries.Line)
            .Concat(new SoundRecord[]
            {
                SoundLibraries.Music("mus_x", "mus_x_in", "mus_x_out"), SoundLibraries.Group("mus_x", "mus_x1.aif", "mus_x2.aif"),
                SoundLibraries.Group("mus_x_in", "mus_x_in.aif"), SoundLibraries.Group("mus_x_out", "mus_x_out.aif"),
                SoundLibraries.Impulse("bang"), SoundLibraries.Group("bang", "bang.aif"),
            }),
        ("a.aif", 100), ("b.aif", 40), ("c.aif", 100), ("d.aif", 60));

    /// <summary>The player and <c>thug</c>; <c>main</c> runs <paramref name="main"/>; <c>dprint</c> lines with their tick. Started.</summary>
    internal static (LevelWorld World, List<string> Log) World(string main, string functions = "")
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}\n{functions}" },
            placements: new[] { LevelWorlds.Player(), SpawnTests.Placement(2, "thug", team: CharacterTeam.TCTF) }, sounds: Library()));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    private static List<string> Dialogue(List<SoundCue> cues) =>
        cues.Where(c => c.Kind is K.DialogueStart or K.DialogueStop).Select(c => $"{c.Kind} {c.Name} {c.Tick}").ToList();

    /// <summary>Steps <paramref name="ticks"/> ticks, collecting every tick's cues.</summary>
    private static List<SoundCue> Run(LevelWorld world, int ticks, List<SoundCue>? into = null)
    {
        into ??= world.Sound.Cues.ToList();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            into.AddRange(world.Sound.Cues.Where(c => !into.Contains(c)));
        }
        return into;
    }

    [Fact]
    public void A_plain_line_is_dropped_while_one_plays_and_block_waits_for_the_end()
    {
        var (world, log) = World("sound_dialog_play_block a\nsleep 10\nsound_dialog_play b\ndprint(\"b\")\n" +
                                 "sound_dialog_play_block c\ndprint(\"c\")");
        var cues = Run(world, 120);
        Assert.Equal(new[] { "DialogueStart a 0", "DialogueStart c 100" }, Dialogue(cues));
        Assert.Equal(new[] { "b 10", "c 100" }, log);
        Assert.Equal("c", world.Sound.DialogueLine);
        Assert.Equal(200, world.Sound.DialogueEndsAt);
    }

    [Fact]
    public void Block_pause_waits_for_the_current_line_and_a_name_without_an_ambient_starts_nothing()
    {
        var (world, log) = World("sound_dialog_play_block c\nsleep 50\nsound_dialog_play_block pause\ndprint(\"after\")\n" +
                                 "sound_dialog_play pause\nsound_dialog_play_pause\ndprint(\"free\")");
        var cues = Run(world, 110);
        Assert.Equal(new[] { "after 100", "free 100" }, log);
        Assert.Equal(new[] { "DialogueStart c 0" }, Dialogue(cues));
        Assert.False(world.Sound.DialoguePlaying);
        Assert.Null(world.Sound.DialogueLine);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Interrupt_cuts_the_line_and_the_end_is_the_stored_duration_or_120_ticks()
    {
        var (world, _) = World("sound_dialog_play c\nsleep 30\nsound_dialog_play_interrupt d\nsleep 70\nsound_dialog_play e");
        var cues = Run(world, 101);
        Assert.Equal(new[] { "DialogueStart c 0", "DialogueStop c 30", "DialogueStart d 30", "DialogueStart e 100" }, Dialogue(cues));
        Assert.Equal(220, world.Sound.DialogueEndsAt);   // e's sample is missing: 120 ticks
        Assert.All(cues.Where(c => c.Kind == K.DialogueStart), c => Assert.Equal((SoundBus.Dialogue, (Vector3?)null), (c.Bus, c.Position)));
    }

    [Fact]
    public void Music_fades_in_linearly_in_ticks_and_stop_cues_the_stop()
    {
        var (world, _) = World("sound_music_start mus_x 0\nsound_music_volume mus_x 0.75 3.0\nsleep 200\n" +
                               "sound_music_volume MUS_X 0.0 2.0\nsound_music_stop mus_x");
        var first = world.Sound.Cues.ToList();
        Assert.Equal(new[] { (K.AmbientStart, 0f, 0f), (K.AmbientVolume, 0.75f, 3f) },
            first.Select(c => (c.Kind, c.Volume, c.FadeSeconds)));
        Assert.All(first, c => Assert.Equal((SoundBus.Music, 0, "mus_x"), (c.Bus, c.Slot, c.Name)));
        Run(world, 90);
        Assert.Equal(0.375f, world.Sound.Ambients.Single().Volume, 4);
        Run(world, 90);
        Assert.Equal(0.75f, world.Sound.Ambients.Single().Volume, 4);
        var cues = Run(world, 30, new List<SoundCue>());
        Assert.Equal(new[] { (K.AmbientVolume, 200), (K.AmbientStop, 200) }, cues.Select(c => (c.Kind, c.Tick)));
        Assert.Empty(world.Sound.Ambients);
    }

    [Fact]
    public void Ambients_take_the_first_free_slot_and_unknown_names_warn_once_in_the_library()
    {
        var (world, _) = World("sound_ambient_start mus_x\nsound_music_start mus_x 0.5\nsound_ambient_start nowhere\n" +
                               "sound_ambient_stop mus_x\nsound_impulse_play bang 0.5\nsound_impulse_play nothing");
        Assert.Equal(new[] { (1, SoundBus.Music, 0.5f) }, world.Sound.Ambients.Select(a => (a.Slot, a.Bus, a.Volume)));
        Assert.Contains(world.Sound.Cues, c => c is { Kind: K.Impulse, Name: "bang", Volume: 0.5f, Position: null });
        Assert.Contains("missing ambient sound nowhere", world.Data.Sounds.Warnings);
        Assert.Contains("missing impulse sound nothing", world.Data.Sounds.Warnings);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Silent_keeps_every_timer_and_marks_the_cues_silent()
    {
        var (world, log) = World("sound_dialog_play_block a\nsound_dialog_play_block b\ndprint(\"b\")");
        world.Sound.Silent = true;
        var cues = Run(world, 101);
        Assert.Equal(new[] { "b 100" }, log);
        Assert.Contains(cues, c => c is { Kind: K.DialogueStart, Name: "b", Silent: true });
    }

    [Fact]
    public void Cues_last_one_tick_and_those_of_main_survive_until_after_tick_0()
    {
        var (world, _) = World("sound_impulse_play bang\nsleep 3\nsound_impulse_play bang");
        world.Step();
        Assert.Equal(new[] { 0 }, world.Sound.Cues.Select(c => c.Tick));
        world.Step();
        Assert.Empty(world.Sound.Cues);
        Run(world, 2);
        Assert.Equal(new[] { 3 }, world.Sound.Cues.Select(c => c.Tick));
    }

    [Fact]
    public void Chr_talk_and_say_speak_at_the_character_and_are_dropped_while_a_line_plays()
    {
        var (world, _) = World("ai2_spawn thug\nchr_talk thug d 0 0\nchr_talk thug a 0 0");
        var thug = world.Characters.Find(BslValue.Of("thug"))!.Fighter;
        var lines = world.Sound.Cues.Where(c => c.Kind == K.DialogueStart).ToList();
        Assert.Equal(("d", (Vector3?)thug.Position), (lines.Single().Name, lines.Single().Position));
        Assert.False(world.Sound.Say("b", null));
        Run(world, 60);
        Assert.True(world.Sound.Say("b", Vector3.One));
    }

    [Fact]
    public void Positional_starts_are_sound_events_with_their_silent_radius()
    {
        var (world, _) = World("");
        world.Sound.Impulse("bang", new Vector3(1, 2, 3));
        world.Sound.Impulse("bang", null);
        Assert.Equal(new[] { new SoundEvent(new Vector3(1, 2, 3), 300, 0, "bang") }, world.Sound.Events);
    }

    [Fact]
    public void The_world_state_after_600_ticks_does_not_depend_on_how_the_sound_player_rolls()
    {
        ulong Run(int seed)
        {
            var (world, _) = World("sound_music_start mus_x\nsound_dialog_play_block a\nsound_dialog_play_block c\nsleep 300\nsound_music_stop mus_x");
            var playing = new Dictionary<int, AmbientPlayback>();
            var random = new Random(seed);
            for (int i = 0; i < 600; i++)
            {
                world.Step();
                foreach (var c in world.Sound.Cues)
                {
                    if (c.Kind == K.AmbientStart) playing[c.Slot] = new AmbientPlayback(world.Data.Sounds.Ambient(c.Name)!, world.Data.Sounds, random);
                    if (c.Kind == K.AmbientStop) playing[c.Slot].Stop();
                }
                foreach (var p in playing.Values) p.Next(1);
            }
            return world.StateHash();
        }
        Assert.Equal(Run(1), Run(2));
    }
}
