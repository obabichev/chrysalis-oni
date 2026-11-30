using OniNextgen.Formats.Templates;
using OniNextgen.Game;
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Viewer;

public class ViewerArgsTests
{
    [Fact]
    public void Level_arguments_parse_as_in_milestone_1()
    {
        var args = ViewerArgs.Parse(new[] { "--level=3", "--exit-after-load", "--camera=1,2,3,0.5,-0.25", "--screenshot=/tmp/a.png" });
        Assert.Equal(3, args.Level);
        Assert.True(args.ExitAfterLoad);
        Assert.Equal(new[] { 1f, 2f, 3f, 0.5f, -0.25f }, args.Camera);
        Assert.Equal("/tmp/a.png", args.Screenshot);
        Assert.True(args.Batch);
        Assert.Null(args.Character);
        Assert.Equal(30, args.SettleFrames);
        Assert.Equal(300, ViewerArgs.Parse(new[] { "--settle=300" }).SettleFrames);
    }

    [Fact]
    public void Character_arguments_select_class_animation_frame_and_orbit()
    {
        var args = ViewerArgs.Parse(new[] { "--character=konoko_generic", "--anim=KONOKOrun_lt", "--frame=12", "--orbit=90,10,4.5" });
        Assert.Equal("konoko_generic", args.Character);
        Assert.Equal("KONOKOrun_lt", args.Animation);
        Assert.Equal(12, args.Frame);
        Assert.Equal(new[] { 90f, 10f, 4.5f }, args.Orbit);
        Assert.False(args.AllCharacters);
        Assert.False(args.Batch);
    }

    [Fact]
    public void Anim_without_frame_leaves_the_frame_unset_so_it_plays()
    {
        var args = ViewerArgs.Parse(new[] { "--character=konoko_generic", "--anim=KONOKOrun_lt" });
        Assert.Equal("KONOKOrun_lt", args.Animation);
        Assert.Null(args.Frame);
    }

    [Theory]
    [InlineData("--frame=-1")]
    [InlineData("--frame=x")]
    [InlineData("--orbit=1,2")]
    [InlineData("--camera=1,2,3")]
    [InlineData("--character=")]
    [InlineData("--settle=0")]
    [InlineData("--spawn=1,2,3")]
    [InlineData("--input=")]
    [InlineData("--look=1")]
    public void Malformed_values_are_ignored(string arg)
    {
        var args = ViewerArgs.Parse(new[] { arg });
        Assert.Equal(new ViewerArgs(null, false, false), args);
    }

    [Fact]
    public void Collision_shows_the_collision_view()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--collision" }).ShowCollision);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1" }).ShowCollision);
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--nav-grid" }).ShowNavGrid);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--collision" }).ShowNavGrid);
    }

    [Fact]
    public void Play_with_an_input_script_is_an_unattended_run()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--input=wait:1s,forward:3s", "--settle=300", "--spawn=-521,0,-570,0" });
        Assert.True(args.Play);
        Assert.Equal("wait:1s,forward:3s", args.Input);
        Assert.True(args.ScriptedPlay);
        Assert.True(args.Batch);
        Assert.Equal(new[] { -521f, 0f, -570f, 0f }, args.Spawn);
        var interactive = ViewerArgs.Parse(new[] { "--level=1", "--play" });
        Assert.False(interactive.ScriptedPlay);
        Assert.False(interactive.Batch);
    }

    [Fact]
    public void Look_turns_the_play_camera_every_frame_like_mouse_motion()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--input=wait:1s,back:5s", "--look=40,-2.5" });
        Assert.Equal(new[] { 40f, -2.5f }, args.Look);
        Assert.Null(ViewerArgs.Parse(new[] { "--level=1", "--play" }).Look);
    }

    [Fact]
    public void Flip_lift_is_off_unless_asked_for()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--play", "--flip-lift" }).FlipLift);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).FlipLift);
    }

    [Fact]
    public void Weapon_fade_is_off_unless_asked_for()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--play", "--weapon-fade" }).WeaponFade);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).WeaponFade);
    }

    [Fact]
    public void Armory_lays_out_the_weapon_rack_once()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--play", "--armory" }).LayOutWeapons);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).LayOutWeapons);
    }

    [Fact]
    public void Duel_names_the_partner_class_and_aggression_is_a_fraction()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--duel=striker_easy_1", "--aggression=0.8", "--input=wait:1s" });
        Assert.Equal("striker_easy_1", args.Duel);
        Assert.Equal(0.8f, args.Aggression);
        Assert.True(args.ScriptedPlay);
        Assert.False(args.Passive);
        Assert.True(ViewerArgs.Parse(new[] { "--duel=comguy_1", "--passive" }).Passive);
        Assert.Null(ViewerArgs.Parse(new[] { "--aggression=1.5" }).Aggression);
        Assert.Null(ViewerArgs.Parse(new[] { "--duel=" }).Duel);
    }

    [Fact]
    public void Duel_ai_takes_a_class_name()
    {
        // 5b-3 Task 10: --duel-ai=CLASS is --duel with an AI partner (the class's MELE profile in that level).
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--duel-ai=thug_wh_1", "--input=wait:1s" });
        Assert.Equal("thug_wh_1", args.DuelAi);
        Assert.Null(args.Duel);
        Assert.True(args.Play);
        Assert.Null(ViewerArgs.Parse(new[] { "--duel-ai=" }).DuelAi);
        Assert.Null(ViewerArgs.Parse(new[] { "--duel=thug_wh_1" }).DuelAi);
    }

    [Fact]
    public void Range_arguments_parse()
    {
        var args = ViewerArgs.Parse(new[] { "--level=19", "--range=elite_med_1", "--weapon=w2_sap", "--partner-weapon=w4_psm", "--partners=3" });
        Assert.Equal(("elite_med_1", "w2_sap", "w4_psm", 3), (args.Range, args.Weapon, args.PartnerWeapon, args.Partners));
        Assert.True(args.Play);   // --range plays the level
        var plain = ViewerArgs.Parse(new[] { "--level=1", "--play" });
        Assert.Equal((null, null, null, 1), (plain.Range, plain.Weapon, plain.PartnerWeapon, plain.Partners));
        Assert.Equal(1, ViewerArgs.Parse(new[] { "--partners=0" }).Partners);
        Assert.Equal(1, ViewerArgs.Parse(new[] { "--partners=9" }).Partners);
        Assert.Null(ViewerArgs.Parse(new[] { "--range=" }).Range);
        Assert.Equal(new[] { 90f, -10f, 3f }, ViewerArgs.Parse(new[] { "--freeze-orbit=90,-10,3" }).FreezeOrbit);
        Assert.Null(plain.FreezeOrbit);
    }

    [Fact]
    public void Range_with_input_is_batch()
    {
        var scripted = ViewerArgs.Parse(new[] { "--level=1", "--range=striker_easy_1", "--weapon=w1_tap", "--input=wait:1s,fire:3s" });
        Assert.True(scripted.ScriptedPlay);
        Assert.True(scripted.Batch);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--range=striker_easy_1", "--weapon=w1_tap" }).Batch);   // watched by hand
    }

    [Fact]
    public void Script_flags_parse_and_the_script_check_plays_unattended()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--no-scripts", "--script-trace", "--from-save=3" });
        Assert.Equal((true, true, (int?)3, (int?)null), (args.NoScripts, args.ScriptTrace, args.FromSave, args.ScriptCheck));
        Assert.False(args.Batch);
        var plain = ViewerArgs.Parse(new[] { "--level=1", "--play" });
        Assert.Equal((false, false, (int?)null), (plain.NoScripts, plain.ScriptTrace, plain.FromSave));

        var check = ViewerArgs.Parse(new[] { "--level=2", "--script-check=180" });
        Assert.Equal(180, check.ScriptCheck);
        Assert.True(check.Play);
        Assert.True(check.Batch);
        Assert.Null(ViewerArgs.Parse(new[] { "--script-check=0" }).ScriptCheck);
        Assert.Null(ViewerArgs.Parse(new[] { "--from-save=-1" }).FromSave);
    }

    [Fact]
    public void Exec_lines_run_at_their_ticks_in_order()
    {
        var args = ViewerArgs.Parse(new[]
        {
            "--level=1", "--play", "--exec=60:trig_activate 3", "--exec=0:particle forcefield1 do start", "--exec=60:trig_activate 2",
            "--exec=x:bad", "--exec=5", "--exec=-1:bad",
        });
        Assert.Equal(new[] { (60, "trig_activate 3"), (0, "particle forcefield1 do start"), (60, "trig_activate 2") }, args.Exec);
        Assert.False(args.Batch);
        Assert.Empty(ViewerArgs.Parse(new[] { "--level=1" }).Exec);
    }

    [Fact]
    public void Mute_silences_the_sound_but_is_not_a_batch_flag()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--play", "--mute" }).Mute);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--mute" }).Batch);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).Mute);
    }

    [Fact]
    public void No_intro_and_keep_modals_parse_and_are_not_batch_flags()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--no-intro", "--keep-modals" });
        Assert.Equal((true, true, false), (args.NoIntro, args.KeepModals, args.Batch));
        var hud = ViewerArgs.Parse(new[] { "--level=1", "--play", "--no-overlay", "--hud-help", "--classic-font", "--hud-mirror" });
        Assert.Equal((true, true, false, false), (hud.NoOverlay, hud.HudHelp, args.NoOverlay, args.HudHelp));
        Assert.Equal((true, true, false, false), (hud.ClassicFont, hud.HudMirror, args.ClassicFont, args.HudMirror));
        var consoles = ViewerArgs.Parse(new[] { "--level=1", "--play", "--keep-modals=consoles" });
        Assert.Equal((true, true, false), (consoles.KeepModals, consoles.KeepConsolesOnly, args.KeepConsolesOnly));
        var plain = ViewerArgs.Parse(new[] { "--level=1" });
        Assert.Equal((false, false), (plain.NoIntro, plain.KeepModals));
    }

    [Fact]
    public void Labels_start_shown_with_the_flag_and_are_not_a_batch_flag()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--labels" });
        Assert.Equal((true, false), (args.Labels, args.Batch));
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).Labels);
    }

    [Fact]
    public void Ai_debug_flag_parses()
    {
        // Milestone 5b-1: --ai-debug starts Play with the AI debug overlay shown (F11 toggles it); not a batch flag.
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--ai-debug" });
        Assert.Equal((true, false), (args.AiDebug, args.Batch));
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).AiDebug);
    }

    [Fact]
    public void A_playthrough_plays_unattended()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--playthrough=scripts/playthroughs/level1.txt" });
        Assert.Equal("scripts/playthroughs/level1.txt", args.Playthrough);
        Assert.True(args.Play);
        Assert.True(args.Batch);
        Assert.Null(ViewerArgs.Parse(new[] { "--level=1", "--playthrough=" }).Playthrough);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1" }).Play);
    }

    [Fact]
    public void A_drive_plays_unattended_from_the_first_or_the_last_save_point()
    {
        var args = ViewerArgs.Parse(new[] { "--level=8", "--drive=last" });
        Assert.Equal("last", args.Drive);
        Assert.True(args.Play);
        Assert.True(args.Batch);
        Assert.Equal("first", ViewerArgs.Parse(new[] { "--level=8", "--drive=first" }).Drive);
        Assert.Null(ViewerArgs.Parse(new[] { "--level=8", "--drive=middle" }).Drive);
    }

    [Fact]
    public void Character_all_is_the_smoke_run()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--character=all", "--exit-after-load" }).AllCharacters);
    }

    [Theory]
    [InlineData("--language=ru", "ru")]
    [InlineData("--language=EN", "en")]
    [InlineData("--language=de", null)]
    [InlineData("--language=", null)]
    public void Language_flag_takes_en_or_ru_for_the_run(string arg, string? expected)
    {
        var args = ViewerArgs.Parse(new[] { arg });
        Assert.Equal(expected, args.Language);
        Assert.False(args.Batch);
    }

    [Fact]
    public void Menu_flag_names_a_screen_and_with_a_screenshot_is_a_batch_run()
    {
        var args = ViewerArgs.Parse(new[] { "--menu=test" });
        Assert.Equal("test", args.Menu);
        Assert.False(args.Batch);
        Assert.True(ViewerArgs.Parse(new[] { "--menu=test", "--screenshot=/tmp/menu.png" }).Batch);
        Assert.Null(ViewerArgs.Parse(new[] { "--menu=" }).Menu);
    }

    [Fact]
    public void Dev_and_menu_flags_parse()
    {
        var args = ViewerArgs.Parse(new[] { "--dev", "--menu=settings-audio" });
        Assert.True(args.Dev);
        Assert.Equal("settings-audio", args.Menu);
        Assert.False(ViewerArgs.Parse(Array.Empty<string>()).Dev);
        Assert.False(args.Batch);
    }

    [Fact]
    public void Menu_with_screenshot_is_a_batch_run()
    {
        var args = ViewerArgs.Parse(new[] { "--menu=main", "--screenshot=/tmp/main.png" });
        Assert.True(args.Batch);
        Assert.True(args.ShowsMenu);
        Assert.False(ViewerArgs.Parse(new[] { "--screenshot=/tmp/level.png", "--level=1" }).ShowsMenu);
    }

    [Theory]
    [InlineData("--difficulty=easy", Difficulty.Easy)]
    [InlineData("--difficulty=Normal", Difficulty.Normal)]
    [InlineData("--difficulty=HARD", Difficulty.Hard)]
    [InlineData("--difficulty=nightmare", null)]
    [InlineData("--difficulty=1", null)]
    [InlineData("--difficulty=", null)]
    public void Difficulty_flag_parses_and_rejects_unknown_names(string arg, Difficulty? expected)
    {
        var args = ViewerArgs.Parse(new[] { arg });
        Assert.Equal(expected, args.Difficulty);
        Assert.False(args.Batch);
        Assert.Null(ViewerArgs.Parse(Array.Empty<string>()).Difficulty);
    }

    [Fact]
    public void Save_root_slot_and_unlock_all_parse()
    {
        var args = ViewerArgs.Parse(new[] { "--level=2", "--play", "--from-save=3", "--slot=2", "--save-root=/tmp/oni saves", "--unlock-all" });
        Assert.Equal("/tmp/oni saves", args.SaveRoot);
        Assert.Equal(2, args.Slot);
        Assert.True(args.UnlockAll);
        Assert.Equal(3, args.FromSave);
        Assert.False(args.Batch);
        var none = ViewerArgs.Parse(Array.Empty<string>());
        Assert.Null(none.SaveRoot);
        Assert.Null(none.Slot);
        Assert.False(none.UnlockAll);
        Assert.Null(ViewerArgs.Parse(new[] { "--save-root=" }).SaveRoot);
    }

    [Theory]
    [InlineData("--slot=0")]
    [InlineData("--slot=4")]
    [InlineData("--slot=-1")]
    [InlineData("--slot=two")]
    [InlineData("--slot=")]
    public void Slot_outside_1_to_3_is_ignored(string arg)
    {
        Assert.Null(ViewerArgs.Parse(new[] { arg }).Slot);
    }

    [Fact]
    public void Settings_file_flag_parses_and_is_not_a_batch_flag()
    {
        var args = ViewerArgs.Parse(new[] { "--settings=/tmp/oni check/settings.cfg", "--menu=settings-video" });
        Assert.Equal("/tmp/oni check/settings.cfg", args.SettingsFile);
        Assert.False(args.Batch);
        Assert.Null(ViewerArgs.Parse(Array.Empty<string>()).SettingsFile);
        Assert.Null(ViewerArgs.Parse(new[] { "--settings=" }).SettingsFile);
    }

    [Fact]
    public void Menu_input_is_a_batch_run_that_shows_the_menu()
    {
        var args = ViewerArgs.Parse(new[] { "--menu-input=/repo/scripts/menu-runs/new-game-continue.txt", "--save-root=/tmp/saves" });
        Assert.Equal("/repo/scripts/menu-runs/new-game-continue.txt", args.MenuInput);
        Assert.Null(args.Menu);
        // Unattended (no dialogs, no intro, the mouse never captured, the stored video settings ignored), on the main menu.
        Assert.True(args.Batch);
        Assert.True(args.ShowsMenu);
        Assert.Equal(StartScreen.MainMenu, BootFlow.Choose(args));
        Assert.False(BootFlow.PlaysIntro(args, introSeen: false));
        Assert.Null(ViewerArgs.Parse(Array.Empty<string>()).MenuInput);
        Assert.Null(ViewerArgs.Parse(new[] { "--menu-input=" }).MenuInput);
    }

    [Fact]
    public void Saves_runs_the_fight_sweep_with_the_check_and_save_every_restores_in_place()
    {
        var args = ViewerArgs.Parse(new[] { "--level=8", "--saves=2", "--saves-seed=7", "--saves-window=600" });
        // --saves=K is a fight sweep from save point K (unattended Play) with the save check on.
        Assert.Equal(2, args.Saves);
        Assert.Equal(2, args.Fights);
        Assert.True(args.Play);
        Assert.True(args.Batch);
        Assert.Equal(7, args.SavesSeed);
        Assert.Equal(600, args.SavesWindow);
        // The check's defaults; and no check without --saves.
        var plain = ViewerArgs.Parse(new[] { "--level=8", "--saves=0" });
        Assert.Equal((0, 1, 900), (plain.Saves, plain.SavesSeed, plain.SavesWindow));
        Assert.Null(ViewerArgs.Parse(new[] { "--level=8", "--fights=0" }).Saves);
        Assert.Null(ViewerArgs.Parse(new[] { "--saves=-1" }).Saves);
        Assert.Null(ViewerArgs.Parse(new[] { "--saves=x" }).Saves);
        Assert.Equal(900, ViewerArgs.Parse(new[] { "--saves-window=0" }).SavesWindow);
        // --save-every=N: with --drive or --fights, a capture and a restore in place every N ticks.
        var every = ViewerArgs.Parse(new[] { "--level=8", "--drive=first", "--save-every=3600" });
        Assert.Equal(3600, every.SaveEvery);
        Assert.Equal("first", every.Drive);
        Assert.Null(ViewerArgs.Parse(new[] { "--save-every=0" }).SaveEvery);
        Assert.Null(ViewerArgs.Parse(Array.Empty<string>()).SaveEvery);
        // --saves-check: the check on a --playthrough run (saves-check's scenes).
        Assert.True(ViewerArgs.Parse(new[] { "--level=12", "--from-save=4", "--playthrough=x.txt", "--saves-check" }).SavesCheck);
        Assert.False(ViewerArgs.Parse(new[] { "--level=12", "--playthrough=x.txt" }).SavesCheck);
    }

    [Fact]
    public void Quit_after_counts_frames_from_a_level_start_of_any_or_one_level()
    {
        var any = ViewerArgs.Parse(new[] { "--level=2", "--play", "--quit-after=3" });
        Assert.Equal((3, (int?)null), (any.QuitAfter, any.QuitAfterLevel));
        Assert.True(any.Batch);
        var third = ViewerArgs.Parse(new[] { "--level=2", "--play", "--quit-after=3:1" });
        Assert.Equal((1, (int?)3), (third.QuitAfter, third.QuitAfterLevel));
        Assert.Null(ViewerArgs.Parse(new[] { "--quit-after=0" }).QuitAfter);
        Assert.Null(ViewerArgs.Parse(new[] { "--quit-after=a:1" }).QuitAfter);
    }

    [Fact]
    public void Challenge_flags_start_a_challenge_unattended()
    {
        var args = ViewerArgs.Parse(new[] { "--challenge=arena", "--challenge-check=3" });
        Assert.Equal(("arena", (int?)3), (args.Challenge, args.ChallengeCheck));
        Assert.True(args.Batch);
        Assert.False(args.ShowsMenu);
        var plain = ViewerArgs.Parse(new[] { "--challenge=range" });
        Assert.Equal(("range", (int?)null), (plain.Challenge, plain.ChallengeCheck));
        Assert.False(plain.ShowsMenu);
        Assert.Null(ViewerArgs.Parse(new[] { "--challenge-check=0" }).ChallengeCheck);
    }
}
