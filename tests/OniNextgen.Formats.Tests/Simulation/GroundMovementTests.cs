using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class GroundMovementTests
{
    private static ControllerDriver Konoko(float facing = 0, ICollisionWorld? world = null) =>
        new(MoveAnimations.Konoko(), world, facing: facing);

    [Fact]
    public void Walking_with_the_walk_modifier_waits_for_atomic_steps_and_running_interrupts_them()
    {
        var walk = Move(North, walk: true);
        var d = Konoko().Run(walk, 40);
        Assert.StartsWith("KONOKOwalk_start_", d.Played[0]);
        Assert.Equal(25, d.Played.TakeWhile(p => p.StartsWith("KONOKOwalk_start_")).Count());
        string step = d.Controller.Animation.ShortName;
        Assert.Contains(step, new[] { "KONOKOwalk_lt", "KONOKOwalk_rt" });

        // Dropping the modifier mid-step: Run replaces the atomic walk step at once (replace-atomic shortcut, by to state).
        d.Run(Move(North), 1);
        Assert.Equal(step == "KONOKOwalk_lt" ? "KONOKOrun_rt" : "KONOKOrun_lt", d.Controller.Animation.ShortName);
        Assert.Equal(15, d.Controller.BlendLength);
    }

    [Fact]
    public void Releasing_mid_walk_step_finishes_the_step_then_stops_by_the_steps_to_state()
    {
        var d = Konoko().Run(Move(North, walk: true), 30);
        var step = d.Controller.Animation;
        int left = step.FrameCount - d.Controller.Frame;
        d.Idle(left);
        Assert.Equal(step.ShortName, d.Controller.Animation.ShortName);
        d.Idle(1);
        Assert.Equal(step.ToState == AnimationState.WalkingLeftDown ? "KONOKOwalk_stop_lt" : "KONOKOwalk_stop_rt",
            d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_small_turn_sets_off_at_once_and_finishes_turning_while_starting()
    {
        var d = Konoko().Run(Move(West), 1);   // 90° to the left
        Assert.Equal("KONOKOrun1stepa", d.Controller.Animation.ShortName);
        Assert.Equal(12 * MathF.PI / 180, d.Controller.Facing, 4);
        d.Run(Move(West), 7);
        Assert.Equal(MathF.PI / 2, d.Controller.Facing, 4);
    }

    [Fact]
    public void A_big_turn_from_standing_plays_the_turn_in_place_then_sets_off()
    {
        var d = Konoko().Run(Move(South + new Vector2(0.2f, 0)), 1);   // about 169° to the left
        Assert.Equal("KONOKOturn_left", d.Controller.Animation.ShortName);
        Assert.Equal(9 * MathF.PI / 180, d.Controller.Facing, 4);
        d.RunUntil(Move(South + new Vector2(0.2f, 0)), c => c.Animation.Type == AnimationType.RunStart);
        float target = MathF.Atan2(0.2f, -1);
        float remaining = MathF.Abs(target - d.Controller.Facing) * 180 / MathF.PI;
        Assert.InRange(remaining, 0, 30 + 12);
        Assert.True(d.Controller.Position.Length() < 0.05f);   // the turn in place has no root motion

        var right = Konoko().Run(Move(South - new Vector2(0.2f, 0)), 1);
        Assert.Equal("KONOKOturn_right", right.Controller.Animation.ShortName);
    }

    [Fact]
    public void Running_turns_at_the_moving_rate_and_the_velocity_turns_with_the_facing()
    {
        var d = Konoko().Run(Move(North), 60).Run(Move(West), 1);
        Assert.Equal(12 * MathF.PI / 180, d.Controller.Facing, 4);
        d.Run(Move(West), 10);
        Assert.Equal(MathF.PI / 2, d.Controller.Facing, 4);
        Assert.Equal("Run", d.Controller.Animation.Type.ToString());
        Assert.True(d.Controller.Velocity.X > 0.8f);
    }

    [Fact]
    public void Holding_sprint_switches_to_the_sprint_cycle_at_the_next_cycle()
    {
        var d = Konoko().Run(Move(North), 40).Run(Move(North, sprint: true), 60);
        Assert.Equal(AnimationVarient.Sprint, d.Controller.Varient);
        Assert.StartsWith("KONSPRrun_", d.Controller.Animation.ShortName);
        d.Run(Move(North), 40);
        Assert.StartsWith("KONOKOrun_", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Double_tapping_a_direction_within_15_ticks_sprints_until_she_stops()
    {
        var d = Konoko().Run(Move(North), 30).Idle(10).Run(Move(North), 60);
        Assert.Equal(AnimationVarient.Sprint, d.Controller.Varient);
        Assert.StartsWith("KONSPRrun_", d.Controller.Animation.ShortName);
        d.Idle(40).Run(Move(North), 80);
        Assert.Equal(AnimationVarient.None, d.Controller.Varient);

        var slow = Konoko().Run(Move(North), 30).Idle(16).Run(Move(North), 60);
        Assert.Equal(AnimationVarient.None, slow.Controller.Varient);
    }
}
