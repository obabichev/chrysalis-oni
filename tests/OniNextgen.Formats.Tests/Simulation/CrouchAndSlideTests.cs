using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class CrouchAndSlideTests
{
    private static ControllerDriver Konoko(ICollisionWorld? world = null) => new(MoveAnimations.Konoko(), world);

    private static readonly MovementIntent Crouch = new(Vector2.Zero, Crouch: true);

    [Fact]
    public void Holding_crouch_goes_down_in_two_steps_and_loops_the_crouch_idle()
    {
        var d = Konoko().Run(Crouch, 70);
        Assert.Equal(new[] { "KONOKOidle2croucha", "KONOKOidle2crouchb", "KONOKOcrouch_idle" }, d.Sequence().Take(3));
        Assert.Equal(6, d.Played.Count(p => p == "KONOKOidle2croucha"));
        Assert.Equal(MovementMode.Crouching, d.Controller.Mode);
        d.Run(Crouch, 49);
        Assert.Equal("KONOKOcrouch_idle", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Releasing_crouch_stands_up_and_releasing_half_way_down_turns_straight_back()
    {
        var down = Konoko().Run(Crouch, 30).Idle(13);
        Assert.Equal(new[] { "KONOKOcrouch2idleb", "KONOKOcrouch2idlea" }, down.Sequence().Skip(3).Take(2));
        Assert.Equal(AnimationState.Standing, down.Controller.State);

        var halfway = Konoko().Run(Crouch, 3).Idle(1);
        Assert.Equal("KONOKOcrouch2idlea", halfway.Controller.Animation.ShortName);   // from CrouchStart, not atomic
    }

    [Fact]
    public void Crouch_and_move_crouch_runs_and_the_walk_modifier_crouch_walks()
    {
        var run = Konoko().Run(Crouch, 20).Run(Move(North, crouch: true), 60);
        Assert.StartsWith("KONOKOcrouch_run_", run.Controller.Animation.ShortName);
        Assert.Equal(MovementMode.Crouching, run.Controller.Mode);
        Assert.True(run.Controller.Position.Z > 15);

        var walk = Konoko().Run(Crouch, 20).Run(Move(North, walk: true, crouch: true), 60);
        Assert.Equal("KONOKOcrouch_walk", walk.Controller.Animation.ShortName);
    }

    [Fact]
    public void Stopping_a_crouch_run_settles_into_the_crouch_idle_through_its_shortcut()
    {
        var d = Konoko().Run(Crouch, 20).Run(Move(North, crouch: true), 40).Run(Crouch, 1);
        Assert.Equal("KONOKOcrouch_idle", d.Controller.Animation.ShortName);
        Assert.Equal(12, d.Controller.BlendLength);
    }

    [Fact]
    public void Stopping_a_crouch_walk_is_a_hole_filled_by_the_crouch_idle_when_the_step_ends()
    {
        var d = Konoko().Run(Crouch, 20).Run(Move(North, walk: true, crouch: true), 30).Run(Crouch, 1);
        Assert.Equal("KONOKOcrouch_walk", d.Controller.Animation.ShortName);   // no (CrouchWalk, Crouch) entry: keep walking
        d.RunUntil(Crouch, c => c.Animation.ShortName != "KONOKOcrouch_walk");
        Assert.Equal("KONOKOcrouch_idle", d.Controller.Animation.ShortName);   // R-Hole-Type
        Assert.Equal(MovementSet.DefaultBlend, d.Controller.BlendLength);
    }

    [Fact]
    public void Releasing_crouch_while_crouch_running_runs_on()
    {
        var d = Konoko().Run(Crouch, 20).Run(Move(North, crouch: true), 40).Run(Move(North), 1);
        Assert.Equal("KONOKOrunstart", d.Controller.Animation.ShortName);
        Assert.Equal(8, d.Controller.BlendLength);
    }

    [Fact]
    public void Pressing_crouch_while_running_rolls_and_the_roll_keeps_its_line()
    {
        var d = Konoko().Run(Move(North), 60).Run(Move(North, crouch: true), 1);
        Assert.Equal("KONCOMcrouch_fw", d.Controller.Animation.ShortName);   // Combat borrowed (R-Varient)
        Assert.Equal(MovementMode.Sliding, d.Controller.Mode);
        float facing = d.Controller.Facing;
        d.Run(Move(West), 45);
        Assert.Equal(facing, d.Controller.Facing);                         // no steering during the roll
        d.Run(Move(West), 1);
        Assert.NotEqual("KONCOMcrouch_fw", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_crouch_tap_from_standing_then_a_direction_does_not_roll()
    {
        // The tap starts a plain crouch, which uses up the press: moving off a moment later runs, it does not roll.
        for (int gap = 0; gap <= 9; gap++)
        {
            var d = Konoko().Run(Crouch, 1).Idle(gap).Run(Move(North), 30);
            Assert.DoesNotContain(d.Played, p => p.Contains("crouch_fw") || p.Contains("slide"));
        }
    }

    [Fact]
    public void A_crouch_press_is_kept_for_8_ticks_but_not_longer()
    {
        // Pressed during the 17-tick atomic running landing (to a running state): 8 ticks before it ends the roll still
        // comes, 9 ticks before it does not, exactly like the jump buffer.
        ControllerDriver LandThenPress(int ticksBeforeEnd)
        {
            var d = Konoko().Run(Move(North), 60).Run(Move(North, jump: true), 1);
            d.RunUntil(Move(North), c => !c.OnFloor);
            d.RunUntil(Move(North), c => c.OnFloor);
            d.Run(Move(North), 1);
            Assert.Equal("KONOKOjump_fw_land_fw", d.Controller.Animation.ShortName);
            int start = d.Played.Count;
            d.Run(Move(North), 17 - ticksBeforeEnd - 1).Run(Move(North, crouch: true), 1).Run(Move(North), ticksBeforeEnd + 1);
            Assert.All(d.Played.Skip(start).Take(17 - 1), p => Assert.Equal("KONOKOjump_fw_land_fw", p));
            return d;
        }
        Assert.Equal("KONCOMcrouch_fw", LandThenPress(7).Controller.Animation.ShortName);
        Assert.Equal("KONCOMcrouch_fw", LandThenPress(8).Controller.Animation.ShortName);
        Assert.DoesNotContain(LandThenPress(9).Played, p => p.Contains("crouch_fw"));
    }

    [Fact]
    public void Holding_crouch_after_the_roll_crouch_runs()
    {
        var d = Konoko().Run(Move(North), 60).Run(Move(North, crouch: true), 80);
        Assert.Equal(new[] { "KONCOMcrouch_fw" }, d.Sequence().Where(n => n.Contains("crouch_fw")));
        Assert.StartsWith("KONOKOcrouch_run_", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Pressing_crouch_while_sprinting_slides_and_the_input_picks_the_follow_up()
    {
        static ControllerDriver Slide() =>
            Konoko().Run(Move(North, sprint: true), 80).Run(Move(North, sprint: true, crouch: true), 1);
        var d = Slide();
        Assert.Equal("KONOKOrun_slide", d.Controller.Animation.ShortName);
        float z = d.Controller.Position.Z;
        d.Idle(40);
        // 40 more slide ticks; ticks 2–5 still blend from the sprint speed (shortcut blend 6).
        float sprint = 20.9f / 16, slide = 38.3f / 41;
        Assert.Equal(40 * slide + (sprint - slide) * (4 + 3 + 2 + 1) / 6f, d.Controller.Position.Z - z, 2);

        Assert.Equal("KONOKOrun_slide_getup", Slide().Idle(41).Controller.Animation.ShortName);
        Assert.Equal("KONOKOrun_slide_crouch", Slide().Run(Crouch, 41).Controller.Animation.ShortName);
        Assert.Equal("KONOKOrun_slide_run", Slide().Run(Move(North), 41).Controller.Animation.ShortName);
    }

    [Fact]
    public void Jump_is_ignored_while_crouched_and_crouch_does_nothing_in_the_air()
    {
        var crouched = Konoko().Run(Crouch, 30).Run(new MovementIntent(Vector2.Zero, Jump: true, Crouch: true), 30);
        Assert.DoesNotContain(crouched.Played, p => p.Contains("jump"));
        Assert.Equal("KONOKOcrouch_idle", crouched.Controller.Animation.ShortName);

        var air = Konoko().Run(new MovementIntent(Vector2.Zero, Jump: true), 8).Run(new MovementIntent(Vector2.Zero, Crouch: true), 10);
        Assert.False(air.Controller.OnFloor);
        Assert.Equal("KONOKOjump_idle", air.Controller.Animation.ShortName);
        air.RunUntil(new MovementIntent(Vector2.Zero, Crouch: true), c => c.OnFloor);
        air.Run(new MovementIntent(Vector2.Zero, Crouch: true), 40);
        Assert.Equal(MovementMode.Crouching, air.Controller.Mode);   // after the landing, held crouch crouches
    }

    [Fact]
    public void The_capsule_shrinks_with_the_pelvis_and_grows_back_only_where_it_fits()
    {
        var d = Konoko().Run(Crouch, 20);
        Assert.Equal(4 + 2 * 3.5f, d.Controller.Shape.Top, 3);   // 1.85 × 5.04 is below the minimum capsule
        d.Idle(20);
        Assert.Equal(1.85f * 9.32f, d.Controller.Shape.Top, 3);

        // Crouch-run under a slab 12 units up, then let go of crouch: she stands, but the capsule stays low under the slab.
        var low = BoxCollisionWorld.Flat().Add(new Vector3(-50, 12, 30), new Vector3(50, 20, 200));
        var under = Konoko(low).Run(Crouch, 20).Run(Move(North, crouch: true), 200).Idle(30);
        Assert.True(under.Controller.Position.Z > 40);
        Assert.Equal(11, under.Controller.Shape.Top, 3);
    }
}
