using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The commands and engine variables no level system owns (bsl.md §9, R-BslDebug): <c>dprint</c> (the debug line; the
/// text state's <c>dmsg</c> also prints there), the fog and far clip plane, <c>p3_removedangerous</c>, <c>save_point</c>, and the flags scripts assign: <c>wp_disable_fade</c>
/// drives the fade of dropped weapons (R-Drop: set, they never fade; cleared, the configured setting holds),
/// <c>chr_big_head</c> the head size the views draw (R-BigHead, <see cref="LevelWorld.HeadScale"/>), the
/// others are kept for the systems that read them (<c>ui_suppress_prompt</c>, the cheats, …).
/// </summary>
public static class BasicCommands
{
    /// <summary>The engine flags scripts assign, all false at load (BSL:Variables).</summary>
    public static readonly IReadOnlyList<string> Flags = new[]
    {
        "wp_disable_fade", "ui_suppress_prompt", "invincible", "omnipotent", "chr_big_head", "marketing_line_off",
        "ai2_boss_battle", "ai2_ignore_player", "unstoppable",
    };

    /// <summary>R-BigHead: the flag that draws everyone with a big head (<see cref="LevelWorld.HeadScale"/>).</summary>
    public const string BigHead = "chr_big_head";

    /// <summary>
    /// R-BigHead: how big: the original's <c>chr_big_head_amount</c> at load [L]. No script assigns it, so ours keeps it a
    /// constant rather than an engine variable (a new variable would change every capture's bytes).
    /// </summary>
    public const float BigHeadAmount = 4;

    public static void Register(LevelWorld world)
    {
        var commands = world.Commands;
        var variables = world.Variables;
        commands.Register("dprint", "astring:string", c => Print(world, c));
        commands.Register("gs_farclipplane_set", "plane:float", c =>
        {
            world.Fog = world.Fog with { FarClip = c.Float(0) };
            return CommandResult.Done();
        });
        // p3_removedangerous (level 18, "kill all weapon particles" before its cutscenes): every particle fired from a
        // weapon (it has a shooter) goes at once, without its die events.
        commands.Register("p3_removedangerous", "", _ =>
        {
            var particles = world.Combat.Particles;
            foreach (var p in particles.Particles.Where(p => p.Alive && p.Shooter is not null).ToList()) particles.Kill(p, raiseDie: false);
            return CommandResult.Done();
        });
        commands.Register("gl_fog_start_changeto", "start_val:float [frames:int]", c =>
        {
            world.ChangeFogStart(c.Float(0), c.Has(1) ? c.Int(1) : 0);
            return CommandResult.Done();
        });

        var fog = FogState.Default;
        variables.Define("save_point", BslValue.Of(world.Options.SavePoint));
        variables.Define("gl_fog_red", BslValue.Of(fog.Color.X));
        variables.Define("gl_fog_green", BslValue.Of(fog.Color.Y));
        variables.Define("gl_fog_blue", BslValue.Of(fog.Color.Z));
        variables.Define("gl_fog_start", BslValue.Of(fog.Start));
        variables.Define("gl_fog_end", BslValue.Of(fog.End));
        foreach (var flag in Flags) variables.Define(flag, BslValue.Of(false));

        bool configuredNoFade = world.Combat.DisableFade;
        variables.Changed += (name, value) =>
        {
            var f = world.Fog;
            switch (name)
            {
                case "gl_fog_red": world.Fog = f with { Color = f.Color with { X = value.Float } }; break;
                case "gl_fog_green": world.Fog = f with { Color = f.Color with { Y = value.Float } }; break;
                case "gl_fog_blue": world.Fog = f with { Color = f.Color with { Z = value.Float } }; break;
                case "gl_fog_start": world.Fog = f with { Start = value.Float }; break;
                case "gl_fog_end": world.Fog = f with { End = value.Float }; break;
                case "wp_disable_fade": world.Combat.DisableFade = configuredNoFade || value.AsBool; break;
            }
        };
    }

    private static CommandResult Print(LevelWorld world, CommandContext call)
    {
        world.Print(call.Str(0));
        return CommandResult.Done();
    }
}

/// <summary>
/// Spec §7.7: every command name the data of either set calls (bsl.md §12, 151 names) exists from the start, as a stub
/// that takes any arguments, warns once per name and returns its type's default, until a system registers it. Six
/// return a value (the engine's types); <c>playback</c> and <c>playback_block</c> are the engine's aliases of
/// <c>chr_playback</c> and <c>chr_playback_block</c> (a system registers those names).
/// </summary>
public static class CommandStubs
{
    public static readonly IReadOnlyList<string> AllCommandNames = new[]
    {
        "dprint", "particle", "ai2_spawn", "trigvolume_enable", "sound_dialog_play_block", "sound_dialog_play",
        "env_show", "cm_interpolate", "chr_delete", "playback", "ai2_dopath", "chr_animate", "door_unlock",
        "target_set", "trig_deactivate", "input", "ai2_setjobstate", "cinematic_start", "chr_envanim", "env_setanim",
        "cinematic_stop", "door_lock", "ai2_makeignoreplayer", "cm_reset", "cm_interpolate_block", "sound_music_stop",
        "sound_ambient_start", "message", "objective_set", "sound_music_start", "cm_anim", "fade_out", "console_reset",
        "trig_activate", "trig_hide", "begin_cutscene", "message_remove", "env_anim", "ai2_passive", "cutscene_sync",
        "end_cutscene", "obj_create", "text_console", "fade_in", "restore_game", "save_game", "sound_music_volume",
        "cm_wait", "trig_show", "trig_speed", "chr_nocollision", "ai2_attack", "obj_kill", "console_deactivate",
        "playback_block", "trigvolume_count", "chr_set_health", "letterbox", "chr_teleport", "chr_create",
        "cm_anim_block", "ai2_allpassive", "chr_invincible", "trigvolume_reset", "win", "chr_wait_animtype",
        "gs_farclipplane_set", "ai2_takecontrol", "door_open", "ai2_setmovementmode", "chr_lock_active", "ai2_doalarm",
        "ai2_tripalarm", "console_activate", "turret_deactivate", "sound_ambient_stop", "sound_ambient_volume",
        "ai2_lookatme", "ai2_forget", "door_jam", "chr_neutral", "lose", "sound_impulse_play", "lock_keys",
        "trig_reset", "chr_unstoppable", "timer_start", "chr_envanim_block", "ai2_kill", "chr_boss_shield",
        "powerup_spawn", "ai2_setalert", "chr_forceholster", "ai2_movetoflag", "chr_weapon_immune", "env_shade",
        "chr_animate_block", "door_close", "chr_has_lsi", "door_unjam", "ai2_followme", "chr_giveweapon", "obj_shade",
        "cm_detach", "chr_is_player", "chr_changeteam", "splash_screen", "sound_dialog_play_interrupt",
        "p3_removedangerous", "trigvolume_corpse", "gl_fog_start_changeto", "ai2_lookatchar", "cm_jello",
        "give_powerup", "chr_poison", "ai2_neutralbehavior", "chr_inv_reset", "ai2_barabbas_retrievegun",
        "did_kill_griffen", "ai2_makeaware", "ui_flash_element", "ui_show_element", "obj_force_draw", "timer_stop",
        "chr_wait_animation", "chr_death_lock", "weapon_spawn", "chr_super", "chr_shadow", "killed_griffen",
        "chr_peace", "obj_show", "chr_talk", "chr_has_empty_weapon", "particle_temp_stop", "particle_temp_kill",
        "chr_wait_health", "trigvolume_kill", "slowmo", "ai2_makedeaf", "cm_orbit", "chr_full_health",
        "particle_temp_start", "chr_facetoflag", "env_broken", "chr_envanim_stop", "ai2_makeblind",
        "chr_wait_animstate", "dmsg", "chr_focus", "ai2_idle",
    };

    private static readonly Dictionary<string, BslType> Returns = new(StringComparer.Ordinal)
    {
        ["trigvolume_count"] = BslType.Int, ["env_broken"] = BslType.Int, ["did_kill_griffen"] = BslType.Int,
        ["chr_has_lsi"] = BslType.Bool, ["chr_is_player"] = BslType.Bool, ["chr_has_empty_weapon"] = BslType.Bool,
    };

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["playback"] = "chr_playback", ["playback_block"] = "chr_playback_block",
    };

    /// <summary>Stubs every name (names already registered stay), the aliases pointing at their engine names.</summary>
    public static void Register(CommandRegistry registry)
    {
        foreach (var name in AllCommandNames)
        {
            var target = Aliases.GetValueOrDefault(name, name);
            registry.Stub(target, "*", Returns.GetValueOrDefault(target, BslType.Void));
            if (target != name && !registry.Names.Contains(name)) registry.Alias(name, target);
        }
    }
}
