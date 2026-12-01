using OniNextgen.Game;
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The start of a run (the ruling "Boot flow and developer screens"): the checks never see a menu.</summary>
public class BootFlowTests
{
    private static StartScreen Start(params string[] args) => BootFlow.Choose(ViewerArgs.Parse(args));

    [Fact]
    public void No_flags_start_on_the_main_menu()
    {
        Assert.Equal(StartScreen.MainMenu, Start());
        Assert.Equal(StartScreen.MainMenu, Start("--mute", "--no-intro", "--language=ru"));
        Assert.True(ViewerArgs.Parse(Array.Empty<string>()).ShowsMenu);
    }

    [Theory]
    [InlineData("--level=1")]
    [InlineData("--level=3", "--play")]
    [InlineData("--character=konoko_generic")]
    [InlineData("--print-levels")]
    [InlineData("--level=1", "--dev")]
    [InlineData("--challenge=arena")]
    public void Level_character_and_print_levels_start_directly(params string[] args)
    {
        Assert.Equal(StartScreen.Direct, Start(args));
        Assert.False(ViewerArgs.Parse(args).ShowsMenu);
    }

    /// <summary>The argument lines of walk-, duel-, range-, script-, playthrough- and ai-check.sh (after "--").</summary>
    [Theory]
    [InlineData("--play --no-scripts --level=1 --input=wait:1s,forward:3s,forward+jump:20t,forward:40t,wait:3s --settle=300")]
    [InlineData("--play --no-scripts --level=1 --spawn=-521,0,-570,0 --input=wait:20t,forward:3s --settle=60")]
    [InlineData("--play --no-scripts --level=3 --duel=comguy_1 --input=wait:1s,forward:40t,punch:1t,wait:8t,punch:1t,wait:20t,punch:1t," +
                "wait:40t,crouch+kick:1t,wait:50t,kick:1t,wait:10t,kick:1t,wait:60t,forward+punch:1t,wait:60t --settle=300")]
    [InlineData("--no-scripts --level=19 --range=elite_med_1 --weapon=w4_psm --input=wait:10t,reload:1t,wait:150t,fire:20t,wait:10t " +
                "--settle=300 --partner-weapon=w2_sap --partners=3")]
    [InlineData("--play --level=4 --script-check=180")]
    [InlineData("--play --level=1 --script-check=10 --settle=300")]
    [InlineData("--level=1 --playthrough=/repo/scripts/playthroughs/level1.txt --settle=300")]
    [InlineData("--level=1 --from-save=0 --playthrough=/repo/scripts/ai-scenarios/level1.txt --settle=300")]
    public void Every_check_scripts_argument_line_starts_directly(string line)
    {
        var args = ViewerArgs.Parse(line.Split(' '));
        Assert.Equal(StartScreen.Direct, BootFlow.Choose(args));
        Assert.False(args.ShowsMenu);
        Assert.False(BootFlow.PlaysIntro(args, introSeen: false) && args.Batch);
    }

    [Fact]
    public void Dev_starts_on_the_developer_picker()
    {
        var args = ViewerArgs.Parse(new[] { "--dev" });
        Assert.True(args.Dev);
        Assert.Equal(StartScreen.DeveloperPicker, BootFlow.Choose(args));
        Assert.False(args.ShowsMenu);
    }

    [Fact]
    public void Menu_flag_shows_that_screen_even_in_a_batch_run()
    {
        Assert.Equal(StartScreen.MainMenu, Start("--menu=main", "--screenshot=/tmp/main.png"));
        Assert.Equal(StartScreen.MainMenu, Start("--menu=help", "--dev"));
        var overPlay = ViewerArgs.Parse(new[] { "--menu=pause", "--level=1", "--play", "--screenshot=/tmp/pause.png" });
        Assert.Equal(StartScreen.Direct, BootFlow.Choose(overPlay));   // the level starts, the pause menu opens over it
        Assert.True(overPlay.ShowsMenu);
        Assert.Equal(StartScreen.Direct, Start("--screenshot=/tmp/nothing.png"));   // a batch flag alone: as before
    }

    [Fact]
    public void Intro_plays_once_unless_batch_or_no_intro()
    {
        var plain = ViewerArgs.Parse(Array.Empty<string>());
        Assert.True(BootFlow.PlaysIntro(plain, introSeen: false));
        Assert.False(BootFlow.PlaysIntro(plain, introSeen: true));
        Assert.True(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--level=1", "--play" }), introSeen: false));
        Assert.False(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--no-intro" }), introSeen: false));
        Assert.False(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--menu=main", "--screenshot=/tmp/m.png" }), introSeen: false));
        Assert.False(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--level=1", "--script-check=5" }), introSeen: false));
    }

    /// <summary>
    /// The final review's fix list: the developer tools (overlay, Main's developer keys, F11 and Shift+F9) are on outside
    /// the menus (--dev, --level, batch checks) and in a game from the menus only with the Developer tools setting.
    /// </summary>
    [Fact]
    public void Developer_tools_are_off_in_menu_games_unless_the_setting_is_on()
    {
        Assert.True(BootFlow.DeveloperTools(menuGame: false, setting: false));
        Assert.True(BootFlow.DeveloperTools(menuGame: false, setting: true));
        Assert.False(BootFlow.DeveloperTools(menuGame: true, setting: false));
        Assert.True(BootFlow.DeveloperTools(menuGame: true, setting: true));
        Assert.True(BootFlow.DeveloperToolsDefault);   // the user's decision: testers keep the tools for now
    }

    /// <summary>A tester build (the export presets' tester_build feature) opens every level by default; other runs keep the progression.</summary>
    [Fact]
    public void Tester_builds_unlock_all_levels_by_default()
    {
        Assert.True(BootFlow.UnlockAllLevelsDefault(testerBuild: true));
        Assert.False(BootFlow.UnlockAllLevelsDefault(testerBuild: false));
        Assert.Equal("tester_build", BootFlow.TesterBuildFeature);
    }

    /// <summary>A level that fails to load or start returns a menu game to the main menu, a developer run to the picker.</summary>
    [Fact]
    public void A_load_failure_returns_a_menu_game_to_the_main_menu()
    {
        Assert.Equal(StartScreen.MainMenu, BootFlow.AfterLoadFailure(menuGame: true));
        Assert.Equal(StartScreen.DeveloperPicker, BootFlow.AfterLoadFailure(menuGame: false));
    }
}
