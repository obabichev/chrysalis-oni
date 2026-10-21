using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-WaitAnim and <c>chr_wait_health</c>: level checks re-made every tick (scripted-characters.md §7.4, §16, §17).</summary>
public class WaitTests
{
    private static (LevelWorld World, List<string> Log) World(string main)
    {
        var thug = SpawnTests.Placement(2, "thug", team: CharacterTeam.TCTF);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
            placements: new[] { LevelWorlds.Player(), thug }));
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
    public void The_name_table_ignores_case_and_underscores_and_knows_the_reload_names()
    {
        Assert.Equal(T.ThrowForwardPunch, AnimationTypeNames.Type("throw_forward_punch"));
        Assert.Equal(T.AutopistolRecoil, AnimationTypeNames.Type("Autopistol_Recoil"));
        Assert.Equal(T.StandingTurnLeft, AnimationTypeNames.Type("standing_turn_left"));
        Assert.Equal(T.PPK, AnimationTypeNames.Type("PPK"));
        Assert.Equal(T.ReloadPhaseRifle, AnimationTypeNames.Type("Reload_Rifle"));
        Assert.Equal(T.ReloadPhaseStream, AnimationTypeNames.Type("Reload_Stream"));
        Assert.Equal(T.ReloadPistol, AnimationTypeNames.Type("Reload_Pistol"));
        Assert.Null(AnimationTypeNames.Type("flying_pigs"));
        Assert.Null(AnimationTypeNames.Type("None"));
        Assert.Equal(S.RunSlide, AnimationTypeNames.State("run_slide"));
        Assert.Null(AnimationTypeNames.State("Nowhere"));
    }

    [Fact]
    public void Chr_wait_animtype_returns_in_the_same_tick_when_already_matching()
    {
        var (world, log) = World("chr_wait_animtype 0 Punch Stand\ndprint(\"now\")");
        Assert.Equal(new[] { "now 0" }, log);
        Assert.Empty(world.Scripts.Tasks);
    }

    [Fact]
    public void Chr_wait_animtype_waits_until_the_type_plays_and_sees_overlays()
    {
        var (world, log) = World(
            "chr_wait_animtype konoko standing_turn_left standing_turn_right\ndprint(\"turned\")\n" +
            "chr_wait_animtype 0 Autopistol_Recoil\ndprint(\"recoil\")\nchr_wait_animtype \"0\" reload_rifle\ndprint(\"reload\")");
        Run(world, 10);
        Assert.Empty(log);
        world.Scripts.Execute("chr_animate 0 KONOKOturn_right");
        world.Step();
        Assert.Equal(new[] { $"turned {world.Tick - 1}" }, log);

        var controller = world.Player!.Controller;
        Run(world, 5);
        controller.Overlay(OverlaySlot.Weapon).Start(MoveAnimations.Overlay("KONPISrecoil_autopistol", T.AutopistolRecoil, S.Anything, S.Anything, 12));
        world.Step();
        Assert.Equal($"recoil {world.Tick - 1}", log[^1]);
        controller.Overlay(OverlaySlot.Weapon).Start(MoveAnimations.Overlay("KONRIFreload_phase_o", T.ReloadPhaseRifle, S.Anything, S.Anything, 60));
        world.Step();
        Assert.Equal($"reload {world.Tick - 1}", log[^1]);
    }

    [Fact]
    public void Unknown_type_names_are_skipped_with_a_warning_and_with_none_left_the_wait_ends()
    {
        var (world, log) = World("chr_wait_animtype 0 flying_pigs\ndprint(\"gone\")\nchr_wait_animtype 0 flying_pigs Punch\ndprint(\"punched\")");
        Assert.Equal(new[] { "gone 0" }, log);
        Assert.Single(world.Log.Diagnostics, d => d.Severity == BslSeverity.Warning && d.Message.Contains("unknown animation type 'flying_pigs'"));
        Run(world, 30);
        Assert.Single(log);   // Punch is valid: still waiting
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void A_missing_character_ends_the_wait_at_once_and_the_dead_are_found()
    {
        var (world, log) = World("chr_wait_animtype nobody Stand\ndprint(\"a\")\nai2_spawn thug\nchr_set_health thug 0\n" +
                                 "chr_wait_health thug 10\ndprint(\"b\")\nchr_wait_animstate thug Standing\ndprint(\"c\")");
        Assert.Equal(new[] { "a 0", "b 0" }, log);   // the dead thug has 0 health: below 10
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Run(world, 200);
        Assert.Equal(new[] { "a 0", "b 0" }, log);   // the dead body is found: it is not standing, the wait goes on
    }

    [Fact]
    public void Chr_wait_animation_and_animstate_and_health_wait_for_their_condition()
    {
        var (world, log) = World("chr_wait_animation 0 KONOKOturn_left KONOKOcrouch_idle\ndprint(\"anim\")\n" +
                                 "chr_wait_animstate 0 Crouch\ndprint(\"state\")\nchr_wait_health 0 50\ndprint(\"health\")");
        Run(world, 5);
        Assert.Empty(log);
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Crouch: true);
        Run(world, 40);
        Assert.Equal(new[] { "anim", "state" }, log.Select(l => l.Split(' ')[0]));   // crouch_idle: both in the same tick
        Assert.Equal(log[0].Split(' ')[1], log[1].Split(' ')[1]);
        world.Scripts.Execute("chr_set_health 0 51");
        Run(world, 3);
        Assert.Equal(2, log.Count);
        world.Scripts.Execute("chr_set_health 0 50");
        world.Step();
        Assert.Equal($"health {world.Tick - 1}", log[^1]);
    }
}
