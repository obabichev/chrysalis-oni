using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The soft lock's movement (milestone 4 spec §1): she faces her target and uses Oni's back runs and sidesteps.</summary>
public class SoftLockMovementTests
{
    private static ControllerDriver Konoko() => new(MoveAnimations.Konoko());

    /// <summary>Move toward <paramref name="direction"/> while facing north (the target is ahead, +Z).</summary>
    private static MovementIntent Locked(Vector2 direction, bool jump = false, bool crouch = false) =>
        new(direction, Jump: jump, Crouch: crouch, Face: North);

    [Fact]
    public void FromHeading_puts_forward_along_the_heading_and_right_clockwise()
    {
        AssertClose(new Vector2(0, 1), MovementIntent.FromHeading(1, 0, new Vector2(0, 5)));
        AssertClose(new Vector2(-1, 0), MovementIntent.FromHeading(0, 1, new Vector2(0, 1)));    // facing +Z, right is −X
        AssertClose(new Vector2(0, -1), MovementIntent.FromHeading(-1, 0, new Vector2(0, 1)));
        Assert.Equal(1, MovementIntent.FromHeading(1, 1, new Vector2(3, 4)).Length(), 4);
        Assert.Equal(Vector2.Zero, MovementIntent.FromHeading(1, 0, Vector2.Zero));
    }

    [Fact]
    public void Directions_relative_to_the_facing_count_diagonals_as_forward_or_back()
    {
        Assert.Equal(MoveDirection.Forward, MoveDirections.Of(North, 0));
        Assert.Equal(MoveDirection.Back, MoveDirections.Of(South, 0));
        Assert.Equal(MoveDirection.Left, MoveDirections.Of(West, 0));        // +X is her left when she faces +Z
        Assert.Equal(MoveDirection.Right, MoveDirections.Of(East, 0));
        Assert.Equal(MoveDirection.Forward, MoveDirections.Of(new Vector2(1, 1), 0));
        Assert.Equal(MoveDirection.Back, MoveDirections.Of(new Vector2(-1, -1), 0));
        Assert.Equal(MoveDirection.Forward, MoveDirections.Of(West, MathF.PI / 2));   // facing +X
        Assert.Equal(MoveDirection.None, MoveDirections.Of(Vector2.Zero, 0));
    }

    [Fact]
    public void Locked_S_backs_away_with_the_back_run_while_she_keeps_facing_the_target()
    {
        var d = Konoko().Idle(2).Run(Locked(South), 80);
        Assert.Equal(new[] { "KONOKOrun_bk_1stepa", "KONOKOrun_bk_start", "KONOKOrun_bk_rt", "KONOKOrun_bk_lt" },
            d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
        Assert.Equal(0f, d.Controller.Facing);
        Assert.True(d.Controller.Position.Z < -40, $"z {d.Controller.Position.Z}");
        Assert.Equal(MovementMode.Moving, d.Controller.Mode);

        d.Run(Locked(Vector2.Zero), 1);
        Assert.Equal("KONOKOrun_bk_stop", d.Controller.Animation.ShortName);   // the back-run stop (it can block, BlockHigh)
    }

    [Fact]
    public void Locked_A_and_D_sidestep_and_a_single_tap_ends_with_the_one_step_stop()
    {
        var left = Konoko().Run(Locked(West), 60);
        Assert.Equal(new[] { "KONOKOss_lt_1stepa", "KONOKOss_lt_start", "KONOKOss_lt_lt", "KONOKOss_lt_rt" },
            left.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
        Assert.True(left.Controller.Position.X > 25, $"x {left.Controller.Position.X}");   // +X is her left
        Assert.Equal(0f, left.Controller.Facing);

        var tap = Konoko().Run(Locked(East), 3).Run(Locked(Vector2.Zero), 40);
        Assert.Equal(new[] { "KONOKOss_rt_1stepa", "KONOKOss_rt_1stepb" },
            tap.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(2));
        Assert.True(tap.Controller.Position.X < -4, $"x {tap.Controller.Position.X}");
    }

    [Fact]
    public void Locked_forward_runs_as_before_and_turning_to_the_side_while_running_sidesteps()
    {
        var d = Konoko().Run(Locked(North), 60);
        Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrunstart", "KONOKOrun_rt" },
            d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(3));
        d.Run(Locked(West), 1);
        Assert.Equal("KONOKOrun_ss_lt", d.Controller.Animation.ShortName);
        Assert.Equal(0f, d.Controller.Facing);
    }

    [Fact]
    public void The_lock_turns_her_toward_the_target_at_the_lock_rate_even_without_moving()
    {
        var d = Konoko();
        d.Run(new MovementIntent(Vector2.Zero, Face: East), 1);
        Assert.Equal(-15f * MathF.PI / 180f, d.Controller.Facing, 4);
        d.Run(new MovementIntent(Vector2.Zero, Face: East), 5);
        Assert.Equal(-MathF.PI / 2, d.Controller.Facing, 4);
        Assert.Contains(d.Controller.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });   // no turn shuffle
    }

    [Fact]
    public void Losing_the_lock_in_a_back_run_stops_first_then_runs_toward_the_move()
    {
        var d = Konoko().Run(Locked(South), 40);
        Assert.Equal("KONOKOrun_bk_rt", d.Controller.Animation.ShortName);
        d.Run(Move(South), 1);
        Assert.Equal("KONOKOrun_bk_stop", d.Controller.Animation.ShortName);
        d.Run(Move(South), 120);
        Assert.Contains("KONOKOrun1stepa", d.Sequence());
        Assert.Equal(MathF.PI, MathF.Abs(d.Controller.Facing), 3);   // turned around toward the move (milestone 3)
    }

    [Fact]
    public void Jump_while_backing_away_is_the_backward_jump_and_crouch_is_the_back_cartwheel()
    {
        var jump = Konoko().Run(Locked(South), 30).Run(Locked(South, jump: true), 1);
        Assert.Equal("KONOKOjump_bk_start", jump.Controller.Animation.ShortName);
        jump.RunUntil(Locked(South), c => !c.OnFloor);
        Assert.True(jump.Controller.Momentum.Y < -0.5f, $"momentum {jump.Controller.Momentum}");   // carried backward

        var cartwheel = Konoko().Run(Locked(South), 3).Run(Locked(South, crouch: true), 1);
        Assert.Equal("KONCOMcrouch_bk", cartwheel.Controller.Animation.ShortName);   // replace-atomic out of the first back step
        Assert.Equal(MovementMode.Sliding, cartwheel.Controller.Mode);
    }

    private static void AssertClose(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-4f, $"expected {expected}, got {actual}");
}
