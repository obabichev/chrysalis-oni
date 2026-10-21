using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Spec §7.7: every command the data uses exists (stubs warn once and return their type's default); the basic commands and engine variables.</summary>
public class CommandStubTests
{
    private static readonly string[] Valued =
        { "trigvolume_count", "env_broken", "did_kill_griffen", "chr_has_lsi", "chr_is_player", "chr_has_empty_weapon" };

    [Fact]
    public void Every_command_name_the_data_uses_is_registered()
    {
        var names = CommandStubs.AllCommandNames;
        Assert.Equal(151, names.Count);
        Assert.Equal(151, names.Distinct(StringComparer.Ordinal).Count());
        var world = LevelWorlds.Box();
        Assert.All(names, n => Assert.True(world.Commands.Contains(n), n));
        Assert.Equal(new[]
            {
                "ai2_allpassive", "ai2_attack", "ai2_doalarm", "ai2_dopath", "ai2_makeignoreplayer", "ai2_passive",
                "ai2_setjobstate", "ai2_setmovementmode", "ai2_spawn", "ai2_takecontrol", "begin_cutscene",
                "chr_animate", "chr_animate_block", "chr_changeteam", "chr_create", "chr_death_lock", "chr_delete",
                "chr_envanim", "chr_envanim_block", "chr_envanim_stop", "chr_focus", "chr_forceholster",
                "chr_full_health", "chr_giveweapon", "chr_has_empty_weapon", "chr_has_lsi", "chr_inv_reset",
                "chr_invincible", "chr_is_player", "chr_lock_active", "chr_neutral", "chr_nocollision",
                "chr_set_health", "chr_talk", "chr_teleport", "chr_wait_animation", "chr_wait_animstate",
                "chr_wait_animtype", "chr_wait_health", "cinematic_start", "cinematic_stop", "cm_anim",
                "cm_anim_block", "cm_detach", "cm_interpolate", "cm_interpolate_block", "cm_orbit", "cm_reset",
                "cm_wait", "console_activate", "console_deactivate", "console_reset", "cutscene_sync", "dmsg",
                "door_close", "door_jam", "door_lock", "door_open", "door_unjam", "door_unlock", "dprint",
                "end_cutscene", "env_anim", "env_broken", "env_setanim", "env_show", "fade_in", "fade_out",
                "give_powerup", "gl_fog_start_changeto", "gs_farclipplane_set", "input", "letterbox", "lock_keys",
                "lose", "message", "message_remove", "obj_create", "obj_kill", "obj_show", "objective_set", "particle",
                "playback", "playback_block", "powerup_spawn", "restore_game", "save_game", "sound_ambient_start",
                "sound_ambient_stop", "sound_ambient_volume", "sound_dialog_play", "sound_dialog_play_block",
                "sound_dialog_play_interrupt", "sound_impulse_play", "sound_music_start", "sound_music_stop",
                "sound_music_volume", "splash_screen", "target_set", "text_console", "timer_start", "timer_stop",
                "trig_activate", "trig_deactivate", "trig_hide", "trig_reset", "trig_show", "trig_speed",
                "trigvolume_corpse", "trigvolume_count", "trigvolume_enable", "trigvolume_kill", "trigvolume_reset",
                "ui_flash_element", "ui_show_element", "weapon_spawn", "win",
            },
            names.Where(n => world.Commands.Find(n)!.Kind == CommandKind.Implemented).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Value_commands_return_their_type_and_playback_is_an_alias()
    {
        var registry = new CommandRegistry();
        CommandStubs.Register(registry);
        Assert.Equal(new[] { BslType.Int, BslType.Int, BslType.Int, BslType.Bool, BslType.Bool, BslType.Bool },
            Valued.Select(n => registry.Find(n)!.Returns));
        Assert.All(CommandStubs.AllCommandNames.Except(Valued), n => Assert.Equal(BslType.Void, registry.Find(n)!.Returns));
        Assert.Equal("chr_playback", registry.Find("playback")!.Name);
        Assert.Equal("chr_playback_block", registry.Find("playback_block")!.Name);
        Assert.All(registry.Names.Select(registry.Find), c => Assert.True(c!.Signature.IsRaw, c.Name));
    }

    [Fact]
    public void A_stub_takes_any_arguments_warns_once_and_returns_its_default()
    {
        var world = LevelWorlds.Box(
            "var int n = 5;\nvar bool lsi = 1;\n" +
            "func void main(void) { n = trigvolume_count(36); lsi = chr_has_lsi(0); ai2_tripalarm konoko 1\nai2_tripalarm(1);\n}");
        world.Start();
        Assert.True(world.Scripts.TryGetGlobal("n", out var n));
        Assert.True(world.Scripts.TryGetGlobal("lsi", out var lsi));
        Assert.Equal((0, 0), (n.Int, lsi.Int));
        Assert.Equal(0, world.Log.Errors);
        Assert.Equal(2, world.Log.StubsUsed["ai2_tripalarm"]);
        Assert.Single(world.Log.Diagnostics, d => d.Message.Contains("'ai2_tripalarm'"));
    }

    [Fact]
    public void Dprint_and_dmsg_set_the_debug_line_and_dmsg_also_shows_a_message()
    {
        var world = LevelWorlds.Box("func void main(void) { dprint(\"hello\"); dmsg(\"there\"); }");
        var printed = new List<string>();
        world.DebugPrinted += printed.Add;
        world.Start();
        Assert.Equal(new[] { "hello", "there" }, printed);
        Assert.Equal("there", world.DebugLine);
        Assert.Equal("there", world.Text.Messages.Single().Text);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Fog_variables_and_the_far_clip_plane_set_the_fog()
    {
        var world = LevelWorlds.Box(
            "func void main(void) { gl_fog_red = .15; gl_fog_green = .25; gl_fog_blue = .35; gl_fog_start = .99; gl_fog_end = .999;" +
            " gs_farclipplane_set 5000\n}");
        Assert.Equal(new FogState(new Vector3(0.25f), 0.975f, 1f, 10000), world.Fog);   // the engine's defaults
        world.Start();
        Assert.Equal(new FogState(new Vector3(0.15f, 0.25f, 0.35f), 0.99f, 0.999f, 5000), world.Fog);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void The_fog_start_changes_linearly_over_the_given_ticks()
    {
        var world = LevelWorlds.Box("func void main(void) { gl_fog_start_changeto 0.915 60\nsleep 90\ngl_fog_start_changeto .5\n}");
        world.Start();
        Assert.Equal(0.975f, world.Fog.Start);
        for (int i = 0; i < 30; i++) world.Step();
        Assert.Equal(0.945f, world.Fog.Start, 4);
        for (int i = 0; i < 30; i++) world.Step();
        Assert.Equal(0.915f, world.Fog.Start, 4);
        for (int i = 0; i < 30; i++) world.Step();
        Assert.Equal(0.915f, world.Fog.Start, 4);   // done; it stays
        world.Step();
        Assert.Equal(0.5f, world.Fog.Start);         // no ticks: at once
        Assert.Equal(0.5f, world.Variables["gl_fog_start"].Float);
    }

    [Fact]
    public void Save_point_and_the_other_engine_variables_exist()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "var int point = 0;\nfunc void main(void) { point = save_point; }" }),
            new LevelWorldOptions { SavePoint = 3 });
        world.Start();
        Assert.True(world.Scripts.TryGetGlobal("point", out var point));
        Assert.Equal(3, point.Int);
        foreach (var name in new[] { "wp_disable_fade", "ui_suppress_prompt", "invincible", "omnipotent", "chr_big_head",
                     "marketing_line_off", "ai2_boss_battle", "ai2_ignore_player", "unstoppable" })
            Assert.Equal((BslType.Bool, 0), (world.Variables[name].Type, world.Variables[name].Int));
        foreach (var name in new[] { "gl_fog_red", "gl_fog_green", "gl_fog_blue", "gl_fog_start", "gl_fog_end" })
            Assert.Equal(BslType.Float, world.Variables[name].Type);
        Assert.Equal(BslType.Int, world.Variables["save_point"].Type);
    }

    [Fact]
    public void Wp_disable_fade_stops_the_fade_and_clearing_it_restores_the_setting()
    {
        var original = LevelWorlds.World(LevelWorlds.Data(), new LevelWorldOptions { Combat = new CombatSettings { DisableFade = false } });
        original.Start();
        Assert.False(original.Combat.DisableFade);
        original.Scripts.Execute("wp_disable_fade = 1");
        Assert.True(original.Combat.DisableFade);
        original.Scripts.Execute("wp_disable_fade = 0");
        Assert.False(original.Combat.DisableFade);

        var remaster = LevelWorlds.Box();   // the remaster's default: dropped weapons never fade
        remaster.Start();
        remaster.Scripts.Execute("wp_disable_fade = 0");
        Assert.True(remaster.Combat.DisableFade);
    }
}
