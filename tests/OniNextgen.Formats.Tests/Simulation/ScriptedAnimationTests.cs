using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Animate, R-Focus and the takeover (scripted-characters.md §7.3, §9.2, §9.4, §16).</summary>
public class ScriptedAnimationTests
{
    /// <summary>
    /// A started level running <paramref name="main"/>: the player at the origin and the TCTF placements
    /// <paramref name="spawn"/> at (30 i, 0, 50); <c>dprint</c> lines go to the log with the tick.
    /// </summary>
    private static (LevelWorld World, List<string> Log) World(string main, params string[] spawn)
    {
        var placements = new[] { LevelWorlds.Player() }
            .Concat(spawn.Select((name, i) => SpawnTests.Placement((uint)(2 + i), name, x: 30 * i, team: CharacterTeam.TCTF))).ToList();
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" }, placements: placements));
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
    public void Chr_animate_with_frames_loops_the_animation_for_them_then_stands_and_ignores_input()
    {
        var (world, _) = World("chr_animate 0 KONOKOturn_left 60 12");
        var konoko = world.Player!;
        Assert.Equal(("TRAMKONOKOturn_left", 61, 12), (konoko.Controller.Animation.Name, konoko.Controller.ScriptLockLeft, konoko.Controller.BlendLength));
        world.PlayerBrain.Input = new PlayerInput(1, 0, MathF.PI);   // forward: ignored while locked
        int playing = 0;
        for (int i = 0; i < 80; i++)
        {
            world.Step();
            if (konoko.Controller.Animation.Name == "TRAMKONOKOturn_left") playing++;
            if (i < 59) Assert.Equal(Vector3.Zero, konoko.Position);
        }
        Assert.Equal(60, playing);   // 30 frames, repeated: 60 ticks
        Assert.False(konoko.Controller.ScriptLocked);
        Assert.True(konoko.Position.Z > 1);   // then her input moves her again
    }

    [Fact]
    public void Chr_animate_without_frames_plays_once_and_the_normal_transitions_follow()
    {
        var (world, _) = World("chr_animate konoko KONOKOturn_left");
        var konoko = world.Player!;
        Assert.Equal(0, konoko.Controller.ScriptLockLeft);
        Run(world, 29);
        Assert.Equal("TRAMKONOKOturn_left", konoko.Controller.Animation.Name);
        Run(world, 2);
        Assert.Equal(T.Stand, konoko.Controller.Animation.Type);
    }

    /// <summary>
    /// R-AnimateCut [L]: without its interpolation argument (or with 0) <c>chr_animate</c> cuts to the new animation;
    /// only a positive one blends. Level 10's outro starts each of Konoko's wall animations (Blown01, Grab, OutroHand) by
    /// moving her to its OBAN's start, metres away and often from another pose: the 8-tick blend we used made her body
    /// morph onto the wall (play-through 3: "the jump onto the wall looks crooked").
    /// </summary>
    [Fact]
    public void Chr_animate_cuts_without_an_interpolation_and_blends_with_one()
    {
        var (world, _) = World("chr_animate 0 KONOKOturn_left");
        var c = world.Player!.Controller;
        Assert.Equal(("TRAMKONOKOturn_left", 0), (c.Animation.Name, c.BlendLength));
        world.Scripts.Execute("chr_animate 0 KONOKOidle2 0 0");
        Assert.Equal(("TRAMKONOKOidle2", 0), (c.Animation.Name, c.BlendLength));
        world.Scripts.Execute("chr_animate 0 KONOKOturn_left 30 6");
        Assert.Equal(("TRAMKONOKOturn_left", 6), (c.Animation.Name, c.BlendLength));
    }

    [Fact]
    public void An_unknown_animation_is_a_script_error_and_the_task_goes_on()
    {
        var (world, log) = World("chr_animate 0 KONOKOno_such_move 60\ndprint(\"after\")");
        Assert.Equal(1, world.Log.Errors);
        Assert.Contains(world.Log.Diagnostics, d => d.Message.Contains("no animation 'KONOKOno_such_move' for konoko"));
        Assert.Equal(new[] { "after 0" }, log);
        world.Scripts.Execute("chr_animate nobody KONOKOidle1");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
    }

    [Fact]
    public void Chr_animate_block_waits_while_a_lock_of_more_than_one_tick_runs()
    {
        var (world, log) = World("chr_animate 0 KONOKOidle2 20\nchr_animate_block 0 KONOKOturn_left 10\ndprint(\"next\")");
        Assert.Empty(log);
        Run(world, 25);
        // The lock is 21 at time 0 and one less after every tick: the Scripts phase of tick 20 sees 1 and goes on.
        Assert.Equal(new[] { "next 20" }, log);
        Assert.True(world.Overrides.For(world.Player!).Animation!.Name == "TRAMKONOKOturn_left");
    }

    [Fact]
    public void A_locked_animation_overrides_an_ais_path()
    {
        var path = PathFollowerTests.Path("p", 1, PathFollowerTests.Mode(PathMovementMode.Run),
            new PathPoint(PathPointType.MoveToFlag, Flag: 1));
        var (world, walker, _) = PathFollowerTests.World(new[] { PathFollowerTests.Flag(1, 0, 300) }, new[] { path });
        world.Scripts.Execute("ai2_dopath walker p");
        world.Scripts.Execute("chr_animate walker KONOKOidle2 100");
        var at = walker.Fighter.Position;
        Run(world, 100);
        Assert.Equal(at, walker.Fighter.Position);
        Run(world, 60);
        Assert.True(walker.Fighter.Position.Z > at.Z + 5);
    }

    [Fact]
    public void A_forced_animation_such_as_a_hit_reaction_ends_the_lock()
    {
        var (world, _) = World("chr_animate 0 KONOKOidle2 600");
        var controller = world.Player!.Controller;
        Assert.Null(controller.TryStart(T.StandingTurnLeft));   // input cannot replace it
        Assert.True(controller.ScriptLocked);
        Assert.NotNull(controller.TryStart(T.StandingTurnLeft, force: true));
        Assert.False(controller.ScriptLocked);
    }

    [Fact]
    public void Chr_focus_follows_the_character_of_that_creation_index_and_0_returns()
    {
        var (world, _) = World("ai2_spawn a\nai2_spawn b\nai2_spawn c", "a", "b", "c");
        Assert.Same(world.Player, world.CameraStar);
        world.Scripts.Execute("chr_focus 3");
        var c = world.Characters.Find(BslValue.Of("c"))!;
        Assert.Equal(3, c.Index);
        Assert.Same(c.Fighter, world.CameraStar);
        world.Scripts.Execute("chr_focus 0");
        Assert.Same(world.Player, world.CameraStar);

        world.Scripts.Execute("chr_focus 2");
        world.Scripts.Execute("chr_delete b");
        Assert.Same(world.Player, world.CameraStar);   // the star left the world
        world.Scripts.Execute("chr_focus 9");
        Assert.Equal(1, world.Log.MissingObjects["character 9"]);
    }

    [Fact]
    public void Ai2_takecontrol_ignores_the_players_input_until_released()
    {
        var (world, _) = World("ai2_takecontrol 1");
        Assert.True(world.TakeControl);
        world.PlayerBrain.Input = new PlayerInput(1, 0, MathF.PI);
        Run(world, 60);
        Assert.Equal(Vector3.Zero, world.Player!.Position);

        world.Scripts.Execute("ai2_takecontrol 0");
        world.PlayerBrain.Input = new PlayerInput(1, 0, MathF.PI);
        Run(world, 60);
        Assert.True(world.Player.Position.Z > 1);
    }
}
