using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Movement with a facing (the combat stance, an AI's target): she keeps facing it and uses Oni's back runs and sidesteps.</summary>
public class FacingMovementTests
{
    private static ControllerDriver Konoko() => new(MoveAnimations.Konoko());

    /// <summary>Move toward <paramref name="direction"/> while facing north (the camera or target is ahead, +Z).</summary>
    private static MovementIntent Facing(Vector2 direction, bool jump = false, bool crouch = false) =>
        new(direction, Jump: jump, Crouch: crouch, Face: North);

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
    public void A_mouse_turn_where_she_stands_plays_the_standing_turn_until_she_faces_it()
    {
        // R-MouseTurn: facing west (+X, her left) from north: the left turn plays while she turns at the face rate.
        var d = Konoko().Idle(2).Run(new MovementIntent(Vector2.Zero, Face: West, MouseTurn: true), 4);
        Assert.Equal("KONOKOturn_left", d.Controller.Animation.ShortName);
        d.Run(new MovementIntent(Vector2.Zero, Face: West, MouseTurn: true), 40);
        Assert.Equal(MathF.PI / 2, d.Controller.Facing, 4);
        Assert.Equal(Vector3.Zero, d.Controller.Position);
        Assert.StartsWith("KONOKOidle", d.Controller.Animation.ShortName);

        // The combat stance's facing turns her without the turn animations.
        var stance = Konoko().Idle(2).Run(new MovementIntent(Vector2.Zero, Face: East), 40);
        Assert.DoesNotContain(stance.Sequence(), n => n.StartsWith("KONOKOturn", StringComparison.Ordinal));
        Assert.Equal(-MathF.PI / 2, stance.Controller.Facing, 4);
    }

    [Fact]
    public void Facing_S_backs_away_with_the_back_run_while_she_keeps_facing_the_target()
    {
        var d = Konoko().Idle(2).Run(Facing(South), 80);
        Assert.Equal(new[] { "KONOKOrun_bk_1stepa", "KONOKOrun_bk_start", "KONOKOrun_bk_rt", "KONOKOrun_bk_lt" },
            d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
        Assert.Equal(0f, d.Controller.Facing);
        Assert.True(d.Controller.Position.Z < -40, $"z {d.Controller.Position.Z}");
        Assert.Equal(MovementMode.Moving, d.Controller.Mode);

        d.Run(Facing(Vector2.Zero), 1);
        Assert.Equal("KONOKOrun_bk_stop", d.Controller.Animation.ShortName);   // the back-run stop (it can block, BlockHigh)
    }

    [Fact]
    public void Facing_A_and_D_sidestep_and_a_single_tap_ends_with_the_one_step_stop()
    {
        var left = Konoko().Run(Facing(West), 60);
        Assert.Equal(new[] { "KONOKOss_lt_1stepa", "KONOKOss_lt_start", "KONOKOss_lt_lt", "KONOKOss_lt_rt" },
            left.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
        Assert.True(left.Controller.Position.X > 25, $"x {left.Controller.Position.X}");   // +X is her left
        Assert.Equal(0f, left.Controller.Facing);

        var tap = Konoko().Run(Facing(East), 3).Run(Facing(Vector2.Zero), 40);
        Assert.Equal(new[] { "KONOKOss_rt_1stepa", "KONOKOss_rt_1stepb" },
            tap.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(2));
        Assert.True(tap.Controller.Position.X < -4, $"x {tap.Controller.Position.X}");
    }

    [Fact]
    public void Facing_forward_runs_as_before_and_turning_to_the_side_while_running_sidesteps()
    {
        var d = Konoko().Run(Facing(North), 60);
        Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrunstart", "KONOKOrun_rt" },
            d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(3));
        d.Run(Facing(West), 1);
        Assert.Equal("KONOKOrun_ss_lt", d.Controller.Animation.ShortName);
        Assert.Equal(0f, d.Controller.Facing);
    }

    [Fact]
    public void The_facing_turns_her_toward_it_at_the_face_rate_even_without_moving()
    {
        var d = Konoko();
        d.Run(new MovementIntent(Vector2.Zero, Face: East), 1);
        Assert.Equal(-15f * MathF.PI / 180f, d.Controller.Facing, 4);
        d.Run(new MovementIntent(Vector2.Zero, Face: East), 5);
        Assert.Equal(-MathF.PI / 2, d.Controller.Facing, 4);
        Assert.Contains(d.Controller.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });   // no turn shuffle
    }

    [Fact]
    public void Losing_the_facing_in_a_back_run_stops_first_then_runs_toward_the_move()
    {
        var d = Konoko().Run(Facing(South), 40);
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
        var jump = Konoko().Run(Facing(South), 30).Run(Facing(South, jump: true), 1);
        Assert.Equal("KONOKOjump_bk_start", jump.Controller.Animation.ShortName);
        jump.RunUntil(Facing(South), c => !c.OnFloor);
        Assert.True(jump.Controller.Momentum.Y < -0.5f, $"momentum {jump.Controller.Momentum}");   // carried backward

        var cartwheel = Konoko().Run(Facing(South), 3).Run(Facing(South, crouch: true), 1);
        Assert.Equal("KONCOMcrouch_bk", cartwheel.Controller.Animation.ShortName);   // replace-atomic out of the first back step
        Assert.Equal(MovementMode.Sliding, cartwheel.Controller.Mode);
    }

    private static void AssertClose(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-4f, $"expected {expected}, got {actual}");
}
