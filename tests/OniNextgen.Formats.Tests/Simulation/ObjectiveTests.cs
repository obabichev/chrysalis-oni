using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Objective (sound.md §5.6), the compass target and the HUD switches.</summary>
public class ObjectiveTests
{
    /// <summary>The impulses cued since the last step (main's before tick 0), then those of the next <paramref name="ticks"/> ticks.</summary>
    private static List<string> Impulses(LevelWorld world, int ticks)
    {
        var heard = world.Sound.Cues.Where(c => c.Kind == SoundCueKind.Impulse && c.Tick == world.Tick).Select(c => $"{c.Name} {c.Tick}").ToList();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            heard.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.Impulse).Select(c => $"{c.Name} {c.Tick}"));
        }
        return heard;
    }

    [Fact]
    public void Objective_set_clamps_prompts_at_once_and_every_30_seconds_until_looked_at()
    {
        var (world, _) = TextStateTests.World("objective_set 9\nsleep 10\nobjective_set 4");
        world.Start();
        Assert.Equal((4, 0), (world.Text.Objective, world.Text.ObjectiveChangedAt));
        Assert.Equal(4, world.Text.Pages!.Pages.Count);
        Assert.True(world.Text.ObjectivePromptVisible);
        var heard = Impulses(world, 1802);   // ticks 0…1801
        Assert.Equal(new[] { "objective_new 0", "objective_prompt 1801" }, heard);
        Assert.Equal(0, world.Text.ObjectiveChangedAt);   // the same page again did nothing
        var prompt = world.Text.Messages.Single(m => m.Key == TextState.NewObjectiveMessage);
        Assert.Equal((1801, 1801 + TextState.PromptTicks), (prompt.StartTick, prompt.EndTick));

        world.Text.ShowObjective();
        Assert.False(world.Text.ObjectivePromptVisible);
        Assert.Equal(1802, world.Text.ObjectiveShownAt);
        Assert.Equal(1802 + TextState.FadeTicks, world.Text.Messages.Single().EndTick);
        Assert.Empty(Impulses(world, 2000));
    }

    [Fact]
    public void The_objective_key_opens_and_closes_the_page_and_it_never_times_out()
    {
        // R-ObjectiveClose: O again and Esc close the page; before, O only restarted its 6 seconds.
        var (world, _) = TextStateTests.World("objective_set 1 silent");
        world.Start();
        Assert.False(world.Text.ObjectivePageOpen);
        world.Text.ToggleObjective();
        Assert.True(world.Text.ObjectivePageOpen);
        world.Step();
        world.Text.ToggleObjective();
        Assert.False(world.Text.ObjectivePageOpen);
        world.Text.ToggleObjective();
        Assert.True(world.Text.ObjectivePageOpen);
        Assert.True(world.Text.CloseObjective());
        Assert.False(world.Text.ObjectivePageOpen);
        Assert.False(world.Text.CloseObjective());   // nothing to close: Esc goes on to pause

        world.Text.ShowObjective();
        for (int i = 0; i < 3600; i++) world.Step();   // it never closes by itself
        Assert.True(world.Text.ObjectivePageOpen);
        Assert.True(world.Text.CloseObjective());
        Assert.False(world.Text.ObjectivePageOpen);
        Assert.False(world.Text.CloseObjective());
    }

    [Fact]
    public void Without_a_page_to_show_the_objective_key_opens_nothing()
    {
        var (world, _) = TextStateTests.World("sleep 1");
        world.Start();
        world.Text.ToggleObjective();
        Assert.False(world.Text.ObjectivePageOpen);
        Assert.False(world.Text.CloseObjective());
    }

    [Fact]
    public void Silent_objectives_and_those_right_after_a_restore_do_not_prompt()
    {
        var (world, _) = TextStateTests.World("objective_set 1 silent\nsleep 10\nobjective_set 2\nsleep 400\nobjective_set 3");
        world.Start();
        Assert.False(world.Text.ObjectivePromptVisible);
        world.Text.RestoredAt = 0;
        var heard = Impulses(world, 411);
        Assert.Equal(new[] { "objective_new 410" }, heard);
        Assert.Equal((3, 410), (world.Text.Objective, world.Text.ObjectiveChangedAt));
    }

    [Fact]
    public void The_prompt_waits_while_ui_suppress_prompt_is_set_and_makes_no_sound_in_the_letterbox()
    {
        var (world, _) = TextStateTests.World("ui_suppress_prompt = 1\nobjective_set 1\nsleep 20\nui_suppress_prompt = 0");
        world.Letterbox = true;
        world.Start();
        Assert.Empty(Impulses(world, 20));
        Assert.Empty(world.Text.Messages);
        Assert.Empty(Impulses(world, 1));
        Assert.Equal("New objective", world.Text.Messages.Single().Text);
    }

    [Fact]
    public void Objective_complete_plays_its_sound_only()
    {
        var (world, _) = TextStateTests.World("objective_complete");
        world.Start();
        Assert.Equal(new[] { "objective_complete 0" }, Impulses(world, 0));
        Assert.Null(world.Text.Objective);
    }

    [Fact]
    public void Target_set_points_at_the_flag_ignores_a_close_one_and_turns_off_with_distance_0()
    {
        var flags = new[]
        {
            new FlagObject(1, new Vector3(100, 0, 50), Vector3.Zero, 0, 7, ""),
            new FlagObject(2, new Vector3(105, 0, 50), Vector3.Zero, 0, 8, ""),
            new FlagObject(3, new Vector3(-40, 10, 0), Vector3.Zero, 0, 9, ""),
        };
        var (world, _) = TextStateTests.World("target_set(7, 30.0)\ntarget_set(8, 5.0)\nsleep 1\ntarget_set(9, 12.0)\nsleep 1\n" +
                                              "target_set(9, 0.0)\ntarget_set(77, 10.0)", objects: LevelWorlds.Objects(flags: flags));
        world.Start();
        Assert.Equal((new Vector3(100, 0, 50), 30f), (world.Text.Target, world.Text.TargetMinDistance));
        world.Step();
        world.Step();   // main's sleep 1 ends in tick 1
        Assert.Equal((new Vector3(-40, 10, 0), 12f), (world.Text.Target, world.Text.TargetMinDistance));
        world.Step();
        Assert.Null(world.Text.Target);
        Assert.Equal(1, world.Log.MissingObjects["flag 77"]);
    }

    [Fact]
    public void A_new_compass_target_plays_the_compass_sound_but_not_a_close_one_or_in_a_cutscene()
    {
        var flags = new[]
        {
            new FlagObject(1, new Vector3(100, 0, 50), Vector3.Zero, 0, 7, ""),
            new FlagObject(2, new Vector3(105, 0, 50), Vector3.Zero, 0, 8, ""),
        };
        var (world, _) = TextStateTests.World("target_set(7, 30.0)\ntarget_set(8, 5.0)", objects: LevelWorlds.Objects(flags: flags));
        world.Start();
        Assert.Equal(new[] { "compass 0" }, Impulses(world, 0));

        var (quiet, _) = TextStateTests.World("target_set(7, 30.0)", objects: LevelWorlds.Objects(flags: flags));
        quiet.Letterbox = true;
        quiet.Start();
        Assert.Empty(Impulses(quiet, 0));
        Assert.NotNull(quiet.Text.Target);
    }

    [Fact]
    public void Ui_elements_show_and_flash_by_name()
    {
        var (world, _) = TextStateTests.World("ui_show_element left 0\nui_flash_element compass 1\nui_flash_element all 1\n" +
                                              "ui_flash_element health 0\nui_show_element top 1");
        world.Start();
        Assert.Equal((false, true), (world.Text.UiShown["left"], world.Text.UiShown["right"]));
        Assert.Equal(TextState.FlashElements.Where(e => e != "health"), world.Text.UiFlashing.Where(e => e.Value).Select(e => e.Key));
        Assert.Single(world.Log.Diagnostics, d => d.Message.Contains("unknown element 'top'"));
        Assert.Equal(0, world.Log.Errors);
    }
}
