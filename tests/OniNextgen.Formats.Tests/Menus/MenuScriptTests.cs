using OniNextgen.Formats.Templates;
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The step language of the scripted menu run (<c>--menu-input</c>; the ruling "Scripted menu run").</summary>
public class MenuScriptTests
{
    [Fact]
    public void Parses_every_step()
    {
        var script = MenuScript.Parse(string.Join('\n',
            "press down",
            "press next_tab",
            "choose new_game",
            "expect screen settings-video",
            "expect screen main",
            "expect focus bind.jump.0",
            "expect absent entry1",
            "expect continue 1 hard",
            "expect play 3 0 easy",
            "expect cutscene",
            "expect slot 2 empty",
            "play ../playthroughs/level1.txt until saved 1",
            "pause",
            "wait 120",
            "restart",
            "key objective",
            "expect objective open",
            "expect objective closed",
            "expect playing",
            "console objective_set 1 silent"));
        Assert.Equal(new MenuStep[]
        {
            new PressStep(1, MenuCommand.Down),
            new PressStep(2, MenuCommand.NextTab),
            new ChooseStep(3, "new_game"),
            new ExpectScreenStep(4, MenuScreenId.Settings, 3),
            new ExpectScreenStep(5, MenuScreenId.Main, 0),
            new ExpectFocusStep(6, "bind.jump.0"),
            new ExpectAbsentStep(7, "entry1"),
            new ExpectContinueStep(8, 1, Difficulty.Hard),
            new ExpectPlayStep(9, 3, 0, Difficulty.Easy),
            new ExpectCutsceneStep(10),
            new ExpectSlotStep(11, 2, SlotState.Empty),
            new PlayStep(12, "../playthroughs/level1.txt", 1),
            new PauseStep(13),
            new WaitStep(14, 120),
            new RestartStep(15),
            new KeyStep(16, "objective"),
            new ExpectObjectiveStep(17, true),
            new ExpectObjectiveStep(18, false),
            new ExpectPlayingStep(19),
            new ConsoleStep(20, "objective_set 1 silent"),
        }, script.Steps);
        // Every command has its word.
        Assert.Equal(Enum.GetValues<MenuCommand>(), new[] { "up", "down", "left", "right", "accept", "back", "next_tab", "previous_tab" }
            .Select(word => ((PressStep)MenuScript.Parse("press " + word).Steps[0]).Command));
    }

    [Fact]
    public void Comments_and_blank_lines_are_skipped()
    {
        var script = MenuScript.Parse("# a run\n\n   \nchoose quit   # the last\r\n  # indented comment\nwait 5\n");
        Assert.Equal(new MenuStep[] { new ChooseStep(4, "quit"), new WaitStep(6, 5) }, script.Steps);
        Assert.Equal("line 4: choose quit", script.Describe(script.Steps[0]));
        Assert.Equal("line 6: wait 5", script.Describe(script.Steps[1]));
        Assert.Empty(MenuScript.Parse("# nothing\n").Steps);
    }

    [Theory]
    [InlineData("choose new_game\njump", 2, "unknown step 'jump'")]
    [InlineData("press sideways", 1, "unknown command 'sideways'")]
    [InlineData("expect screen nowhere", 1, "unknown screen 'nowhere'")]
    [InlineData("expect weather", 1, "unknown expectation 'weather'")]
    [InlineData("expect paused now", 1, "unexpected 'now'")]
    [InlineData("wait 0", 1, "bad number '0'")]
    [InlineData("wait soon", 1, "bad number 'soon'")]
    [InlineData("expect slot 4 empty", 1, "bad slot '4'")]
    [InlineData("expect slot 1 full", 1, "unknown slot state 'full'")]
    [InlineData("expect play 1 10 hard", 1, "bad save point '10'")]
    [InlineData("expect play 0 0 hard", 1, "bad level '0'")]
    [InlineData("play level1.txt until 2", 1, "play FILE until saved K")]
    [InlineData("pause now", 1, "unexpected 'now'")]
    public void Unknown_step_is_a_format_error_with_its_line(string text, int line, string message)
    {
        var ex = Assert.Throws<FormatException>(() => MenuScript.Parse(text));
        Assert.StartsWith($"menu script line {line}: ", ex.Message);
        Assert.Contains(message, ex.Message);
    }

    [Theory]
    [InlineData("choose")]
    [InlineData("choose New Game")]
    [InlineData("choose Quit")]
    [InlineData("expect focus")]
    [InlineData("expect absent a b")]
    public void Choose_needs_an_item_id(string text)
    {
        var ex = Assert.Throws<FormatException>(() => MenuScript.Parse(text));
        Assert.StartsWith("menu script line 1: ", ex.Message);
    }

    [Fact]
    public void Expect_continue_parses_the_difficulty_name()
    {
        // Spec §7: Continue names a level, no save point.
        Assert.Equal(new ExpectContinueStep(1, 1, Difficulty.Easy), MenuScript.Parse("expect continue 1 easy").Steps[0]);
        Assert.Equal(new ExpectContinueStep(1, 19, Difficulty.Normal), MenuScript.Parse("expect continue 19 Normal").Steps[0]);
        Assert.Equal(new ExpectContinueStep(1, 2, Difficulty.Hard), MenuScript.Parse("expect continue 2 HARD").Steps[0]);
        var ex = Assert.Throws<FormatException>(() => MenuScript.Parse("expect continue 1 nightmare"));
        Assert.Contains("unknown difficulty 'nightmare'", ex.Message);
        Assert.Contains("expect continue LEVEL DIFFICULTY", Assert.Throws<FormatException>(() => MenuScript.Parse("expect continue 1 2 hard")).Message);
    }

    [Fact]
    public void Until_saved_counts_the_script_saves()
    {
        // play FILE until saved N: save_game has run N times in the level (the slot no longer records a save point).
        Assert.Equal(new PlayStep(1, "a.txt", 3), MenuScript.Parse("play a.txt until saved 3").Steps[0]);
        Assert.Contains("bad number '0'", Assert.Throws<FormatException>(() => MenuScript.Parse("play a.txt until saved 0")).Message);
    }

    [Fact]
    public void Expect_fps_parses_its_minimum()
    {
        // Task 12: the frame rate judged where the step stands (with a window; a headless run has none to judge).
        Assert.Equal(new ExpectFpsStep(1, 60), MenuScript.Parse("expect fps 60").Steps[0]);
        Assert.Equal("line 2: expect fps 60", MenuScript.Parse("wait 300\nexpect fps 60   # level 1").Describe(new ExpectFpsStep(2, 60)));
        Assert.Contains("bad number '0'", Assert.Throws<FormatException>(() => MenuScript.Parse("expect fps 0")).Message);
        Assert.Contains("expected 'expect fps MINIMUM'", Assert.Throws<FormatException>(() => MenuScript.Parse("expect fps")).Message);
    }

    /// <summary>The full-screen run (scripts/menu-runs/fullscreen-key.txt): Alt+Enter and the window mode.</summary>
    [Fact]
    public void Alt_enter_and_expect_mode_parse()
    {
        var steps = MenuScript.Parse("alt_enter\nexpect mode borderless\nexpect mode windowed").Steps;
        Assert.Equal(new AltEnterStep(1), steps[0]);
        Assert.Equal(new ExpectModeStep(2, WindowModeSetting.Borderless), steps[1]);
        Assert.Equal(new ExpectModeStep(3, WindowModeSetting.Windowed), steps[2]);
        Assert.Contains("unknown window mode 'exclusive'", Assert.Throws<FormatException>(() => MenuScript.Parse("expect mode exclusive")).Message);
        Assert.Contains("unexpected 'now'", Assert.Throws<FormatException>(() => MenuScript.Parse("alt_enter now")).Message);
    }

    /// <summary>The info screen's run (scripts/menu-runs/info-screen.txt): paused, no menu up, a Play screen up.</summary>
    [Fact]
    public void Play_state_expectations_parse()
    {
        var steps = MenuScript.Parse("expect paused\nexpect nomenu\nexpect modal\nexpect screen pause-moves\n").Steps;
        Assert.IsType<ExpectPausedStep>(steps[0]);
        Assert.IsType<ExpectNoMenuStep>(steps[1]);
        Assert.IsType<ExpectModalStep>(steps[2]);
        Assert.Equal(MenuScreenId.PauseMoves, Assert.IsType<ExpectScreenStep>(steps[3]).Screen);
    }

    [Fact]
    public void Parses_the_autosave_steps()
    {
        Assert.Equal(new MenuStep[] { new WaitAutosaveStep(1), new ExpectAutosavesStep(2, 3) }, MenuScript.Parse("wait autosave\nexpect autosaves 3").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect autosaves none"));
        Assert.Equal(new MenuStep[] { new ExpectAliveStep(1) }, MenuScript.Parse("expect alive").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect alive now"));
        Assert.Equal(new MenuStep[] { new ExpectSuspendStep(1, 2, true), new ExpectSuspendStep(2, 1, false) }, MenuScript.Parse("expect suspend 2 yes\nexpect suspend 1 no").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect suspend 1 maybe"));
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect suspend 4 yes"));
        Assert.Equal(new MenuStep[] { new ExpectRestoredStep(1, 2) }, MenuScript.Parse("expect restored 2").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect restored 0"));
    }

    [Fact]
    public void Parses_the_damage_and_file_steps()
    {
        Assert.Equal(new MenuStep[]
        {
            new DamageStep(1, SnapshotKind.Rolling, 2, SnapshotDamage.Garbage), new DamageStep(2, SnapshotKind.LevelStart, 1, SnapshotDamage.Section),
            new DamageStep(3, SnapshotKind.Suspend, 1, SnapshotDamage.Older), new DamageStep(4, SnapshotKind.Rolling, 1, SnapshotDamage.OtherLevel),
            new DamageStep(5, SnapshotKind.Rolling, 3, SnapshotDamage.Carry), new DamageSlotStep(6, 2),
        }, MenuScript.Parse("damage autosave 2 garbage\ndamage level 1 section\ndamage suspend older\ndamage autosave 1 otherlevel\ndamage autosave 3 carry\ndamage slot 2").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("damage autosave 0 garbage"));
        Assert.Throws<FormatException>(() => MenuScript.Parse("damage autosave 1 burnt"));
        Assert.Throws<FormatException>(() => MenuScript.Parse("damage slot 4"));
        Assert.Equal(new MenuStep[]
        {
            new ExpectEnabledStep(1, "restart", true), new ExpectEnabledStep(2, "entry0", false), new ExpectHealthStep(3, 77, false), new ExpectHealthStep(4, 2, true),
            new ExpectFileStep(5, SnapshotKind.Rolling, 1, SnapshotCondition.Damaged), new ExpectFileStep(6, SnapshotKind.LevelStart, 1, SnapshotCondition.Good),
            new ExpectLoadsStep(7, 1), new ExpectSavesStep(8, 2, 0),
        }, MenuScript.Parse("expect enabled restart\nexpect disabled entry0\nexpect health 77\nexpect hypos 2\nexpect autosave 1 damaged\nexpect level 1 good\nexpect loads 1\nexpect saves 2 0").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect autosave 1 fine"));
        Assert.Equal(new MenuStep[] { new ExpectRestoredStep(1, 0) }, MenuScript.Parse("expect restored level").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect saves 0 1"));
    }
}
