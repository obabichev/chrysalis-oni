using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class AirMovementTests
{
    private static ControllerDriver Konoko(ICollisionWorld? world = null, Vector3 position = default) =>
        new(MoveAnimations.Konoko(), world, position);

    private static readonly MovementIntent Jump = new(Vector2.Zero, Jump: true);

    [Fact]
    public void Oncc_air_block_is_read_from_0x08()
    {
        var payload = SyntheticCharacters.ClassPayload(1, 2, 3, 1, 1);
        var air = new PayloadWriter().At(0x08).Single(0.55f).Single(0.06f).Single(1.1f).Single(-4f).Single(0.03f)
            .UInt16(7).UInt16(20).Single(45f).Single(135f).ToArray();
        air.CopyTo(payload, 0);
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCx", payload);
        var read = Oncc.ReadAir(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));
        Assert.Equal(new OnccAir(0.55f, 0.06f, 1.1f, -4f, 0.03f, 7, 20, 45f, 135f), read);
        Assert.Equal(AirPhysics.Konoko, AirPhysics.From(read));
    }

    [Fact]
    public void A_standing_jump_takes_off_when_the_jump_start_ends()
    {
        var d = Konoko().Run(Jump, 1);
        Assert.Equal("KONOKOjump_start", d.Controller.Animation.ShortName);
        d.Idle(6);
        Assert.True(d.Controller.OnFloor);            // 7 frames of crouch-and-push on the ground
        d.Idle(1);
        Assert.False(d.Controller.OnFloor);
        Assert.Equal("KONOKOjump_idle", d.Controller.Animation.ShortName);
        Assert.Equal(8, d.Controller.BlendLength);    // Flying is jump_idle's own from state: the default blend
        Assert.Equal(MovementMode.Airborne, d.Controller.Mode);
    }

    [Fact]
    public void A_tapped_jump_rises_10_64_units_and_lasts_38_ticks()
    {
        var d = Konoko().Run(Jump, 1).Idle(6);
        float peak = 0;
        int air = d.RunUntil(MovementIntent.None, c =>
        {
            peak = MathF.Max(peak, c.Position.Y);
            return c.OnFloor;
        });
        Assert.Equal(10.64f, peak, 2);
        Assert.Equal(38, air);
    }

    [Fact]
    public void Holding_jump_adds_the_jetpack_for_20_ticks_and_rises_18_64_units()
    {
        var d = Konoko().Run(Jump, 7);
        float peak = 0;
        int air = d.RunUntil(Jump, c =>
        {
            peak = MathF.Max(peak, c.Position.Y);
            return c.OnFloor;
        });
        Assert.Equal(18.64f, peak, 2);
        Assert.Equal(54, air);
    }

    [Fact]
    public void Landing_without_input_plays_the_land_and_stands()
    {
        var d = Konoko().Run(Jump, 1).Idle(6);
        d.RunUntil(MovementIntent.None, c => c.OnFloor);
        d.Idle(1);
        Assert.Equal("KONOKOjump_land", d.Controller.Animation.ShortName);
        Assert.Equal(0, d.Controller.Position.Y);
        Assert.Equal(10.64f, d.Controller.LastFallHeight, 2);
        d.Idle(20);
        Assert.Equal(AnimationState.Standing, d.Controller.State);
    }

    [Fact]
    public void A_running_jump_keeps_the_running_speed_through_the_start_and_the_flight_and_lands_running()
    {
        var d = Konoko().Run(Move(North), 60);
        float speed = d.Controller.Velocity.Y;
        Assert.Equal(16.8f / 19, speed, 3);
        d.Run(Move(North, jump: true), 1);
        Assert.Equal("KONOKOjump_fw_start", d.Controller.Animation.ShortName);
        Assert.Equal(6, d.Controller.BlendLength);
        Assert.Equal(speed, d.Controller.Velocity.Y, 3);   // the start animation's own root motion is ignored
        float start = d.Controller.Position.Z;
        d.RunUntil(Move(North), c => c.OnFloor && c.Animation.Type != AnimationType.Jump);
        Assert.Equal(speed * (6 + 38), d.Controller.Position.Z - start, 2);   // 6 more start ticks, 38 in the air
        d.Run(Move(North), 1);
        Assert.Equal("KONOKOjump_fw_land_fw", d.Controller.Animation.ShortName);
        d.Run(Move(North), 17);
        Assert.StartsWith("KONOKOrun_", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_running_jump_keeps_its_speed_with_a_scaled_body()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko(), null, default, 0, new ControllerSettings { BodyScale = 1.75f });
        d.Run(Move(North), 60);
        float speed = d.Controller.Velocity.Y;
        d.Run(Move(North, jump: true), 1);
        d.RunUntil(Move(North), c => !c.OnFloor);
        d.Run(Move(North), 1);
        Assert.Equal(speed, d.Controller.Velocity.Y, 3);
    }

    [Fact]
    public void A_jump_from_the_atomic_first_step_interrupts_it_through_the_replace_atomic_shortcut()
    {
        var d = Konoko().Run(Move(North), 3).Run(Move(North, jump: true), 1);
        Assert.Equal("KONOKOjump_fw_start", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_jump_press_is_kept_for_8_ticks_but_not_longer()
    {
        // Pressed during the 20-tick atomic landing: 8 ticks before it ends the jump still comes, 9 ticks before it does not.
        ControllerDriver LandThenPress(int ticksBeforeEnd)
        {
            var d = Konoko().Run(Jump, 1).Idle(6);
            d.RunUntil(MovementIntent.None, c => c.OnFloor);
            d.Idle(1).Idle(20 - ticksBeforeEnd - 1).Run(Jump, 1).Idle(ticksBeforeEnd + 1);
            return d;
        }
        Assert.Contains("KONOKOjump_start", LandThenPress(7).Played.Skip(60));
        Assert.Contains("KONOKOjump_start", LandThenPress(8).Played.Skip(60));
        Assert.DoesNotContain("KONOKOjump_start", LandThenPress(9).Played.Skip(60));
        // A press while walking (no jump from a walk step, R-Hole-Ignore) is dropped.
        var walk = Konoko().Run(Move(North, walk: true), 30).Run(Move(North, walk: true, jump: true), 1).Run(Move(North, walk: true), 20);
        Assert.DoesNotContain(walk.Played, p => p.Contains("jump"));
    }

    [Fact]
    public void Walking_off_a_ledge_falls_with_the_running_speed_and_no_jetpack()
    {
        var ledge = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 0, 30))
            .Add(new Vector3(-500, -40, -500), new Vector3(500, -30, 500));
        var d = Konoko(ledge).Run(Move(North, jump: false), 30);
        d.RunUntil(Move(North), c => !c.OnFloor);
        Assert.True(d.Controller.Position.Z > 30 - 1.5f);
        d.Run(Move(North), 1);
        Assert.Equal("KONOKOjump_idle", d.Controller.Animation.ShortName);
        Assert.Equal(0.884f, d.Controller.Momentum.Length(), 2);
        d.RunUntil(Move(North, jump: true), c => c.OnFloor);
        Assert.Equal(-30f, d.Controller.Position.Y);
        Assert.Equal(30, d.Controller.LastFallHeight, 2);   // holding jump after walking off adds nothing
    }

    [Fact]
    public void Losing_the_floor_during_an_atomic_walk_step_falls_at_once()
    {
        var ledge = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 0, 6))
            .Add(new Vector3(-500, -40, -500), new Vector3(500, -30, 500));
        var d = Konoko(ledge).Run(Move(North, walk: true), 1);
        d.RunUntil(Move(North, walk: true), c => !c.OnFloor);
        Assert.True(d.Controller.Animation.IsAtomicAt(d.Controller.Frame - 1));   // still in an atomic walk animation
        d.Run(Move(North, walk: true), 1);
        Assert.Equal("KONOKOjump_idle", d.Controller.Animation.ShortName);           // forced through the atomic range
        Assert.False(d.Controller.OnFloor);
    }

    [Fact]
    public void Falling_with_no_floor_reaches_terminal_speed_flails_and_stays_finite()
    {
        var d = Konoko(new BoxCollisionWorld(), new Vector3(0, 0, 0));
        d.Idle(600);
        var c = d.Controller;
        Assert.False(c.OnFloor);
        Assert.Equal(-4f, c.VerticalVelocity);
        Assert.Equal("KONOKOjump_flail", c.Animation.ShortName);
        Assert.True(float.IsFinite(c.Position.Y) && c.Position.Y < -2000);
        Assert.Equal(MovementMode.Airborne, c.Mode);
    }

    [Fact]
    public void A_fall_of_more_than_45_units_flails_and_lands_hard()
    {
        var tower = new BoxCollisionWorld().Add(new Vector3(-20, -10, -20), new Vector3(20, 100, 20))
            .Add(new Vector3(-500, -10, -500), new Vector3(500, 0, 500));
        var d = Konoko(tower, new Vector3(0, 100, 0)).Run(Move(North), 30);
        d.RunUntil(Move(North), c => !c.OnFloor);
        d.RunUntil(MovementIntent.None, c => c.Animation.Type == AnimationType.FallingFlail);
        Assert.InRange(d.Controller.ApexY - d.Controller.Position.Y, 45, 50);
        d.RunUntil(MovementIntent.None, c => c.OnFloor);
        d.Idle(1);
        Assert.Equal("KONCOMjump_land_hd", d.Controller.Animation.ShortName);
        Assert.Equal(100, d.Controller.LastFallHeight, 1);
        d.Idle(27).Idle(1);
        Assert.Equal(6, d.Controller.BlendLength);            // the hard landing's end interpolation
    }

    [Fact]
    public void A_short_fall_lands_softly_and_moving_lands_into_the_run()
    {
        var step = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 20, 30))
            .Add(new Vector3(-500, -10, -500), new Vector3(500, 0, 500));
        var d = Konoko(step, new Vector3(0, 20, 0)).Run(Move(North), 30);
        d.RunUntil(Move(North), c => !c.OnFloor);
        d.RunUntil(Move(North), c => c.OnFloor);
        d.Run(Move(North), 1);
        Assert.Equal("KONOKOjump_land_fw", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_ceiling_stops_the_rise()
    {
        var low = BoxCollisionWorld.Flat().Add(new Vector3(-50, 22, -50), new Vector3(50, 30, 50));
        var d = Konoko(low).Run(Jump, 7);
        float peak = 0;
        d.RunUntil(Jump, c =>
        {
            peak = MathF.Max(peak, c.Position.Y);
            return c.OnFloor;
        });
        Assert.Equal(22 - 1.85f * 10.14f, peak, 2);   // the capsule top (1.85 × the Fly pelvis height) touches the ceiling
    }

    /// <summary>
    /// A crate 11 high (z 0..22) with a wall 5 units behind its south edge (z ≤ −5): the gap is narrower than her
    /// capsule (7), as at the level 1 laser-room crate. Walking off the south edge into the gap must not leave her
    /// hanging in the air on the crate's edge (playtest 3: "stuck in the corner").
    /// </summary>
    private static BoxCollisionWorld CrateByAWall() => BoxCollisionWorld.Flat()
        .Add(new Vector3(-20, 0, 0), new Vector3(20, 11, 22))
        .Add(new Vector3(-50, 0, -15), new Vector3(50, 60, -5));

    [Fact]
    public void Jumping_into_a_gap_narrower_than_her_lands_her_on_the_crate_edge()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko(), CrateByAWall(), new Vector3(0, 11, 21), MathF.PI);
        d.Run(Move(South), 24).Run(Move(South, jump: true), 1);
        d.RunUntil(Move(South), c => !c.OnFloor, limit: 20);
        float lowest = float.MaxValue;
        int air = d.RunUntil(Move(South), c =>
        {
            if (c.Position.Z < 0) lowest = MathF.Min(lowest, c.Position.Y);
            return c.OnFloor;
        }, limit: 120);
        Assert.True(lowest < 11, "never dropped into the gap");      // the case under test: below the crate top, past its edge
        Assert.True(air <= 54, $"hung in the air for {air} ticks");   // no longer than a held jump
        Assert.Equal(11, d.Controller.Position.Y);
        Assert.InRange(d.Controller.Position.Z, -1.5f, 1.5f);         // on the crate's edge, in front of the wall
    }

    [Fact]
    public void Wedged_in_the_corner_she_can_still_walk_away()
    {
        var d = Konoko(CrateByAWall(), new Vector3(0, 11, 10));
        int falls = 0;
        bool wasOnFloor = true;
        for (int i = 0; i < 160; i++)   // keeps pushing into the corner, then stands
        {
            d.Run(i < 120 ? Move(South) : MovementIntent.None, 1);
            if (wasOnFloor && !d.Controller.OnFloor) falls++;
            wasOnFloor = d.Controller.OnFloor;
        }
        Assert.Equal(0, falls);   // the gap is treated like the wall: she stops at the crate's edge
        Assert.Equal(11, d.Controller.Position.Y);
        d.Run(Move(North), 60);
        Assert.True(d.Controller.OnFloor);
        Assert.True(d.Controller.Position.Z > 10, $"still at z {d.Controller.Position.Z}");
    }

    /// <summary>
    /// A crate 11 high (z 0..22) with a wall 7.2 units behind its south edge and a pipe along the wall 3 units below the
    /// crate top (z −7.2..−5.6): she fits into the top of the gap but not past the pipe, so a drop into it stops with
    /// her body on the pipe and nothing under her feet (as at the level 1 desks, whose sloped sides narrow the gap).
    /// </summary>
    private static BoxCollisionWorld CrateByAWallWithAPipe() => BoxCollisionWorld.Flat()
        .Add(new Vector3(-20, 0, 0), new Vector3(20, 11, 22))
        .Add(new Vector3(-50, 6, -7.2f), new Vector3(50, 8, -5.6f))
        .Add(new Vector3(-50, 0, -15), new Vector3(50, 60, -7.2f));

    [Fact]
    public void A_gap_she_fits_into_but_cannot_drop_through_is_refused_like_a_wall()
    {
        // Before: she walked off, the pipe stopped the fall, R-Perch put her back on the very edge, the landing's
        // forward step walked her off again, and so on for good, whatever the keys said.
        var d = Konoko(CrateByAWallWithAPipe(), new Vector3(0, 11, 10));
        int falls = 0;
        bool wasOnFloor = true;
        for (int i = 0; i < 160; i++)
        {
            d.Run(i < 120 ? Move(South) : MovementIntent.None, 1);
            if (wasOnFloor && !d.Controller.OnFloor) falls++;
            wasOnFloor = d.Controller.OnFloor;
        }
        Assert.Equal(0, falls);
        Assert.Equal(11, d.Controller.Position.Y);
        d.Run(Move(North), 60);
        Assert.True(d.Controller.OnFloor);
        Assert.True(d.Controller.Position.Z > 10, $"still at z {d.Controller.Position.Z}");
    }

    [Fact]
    public void Jumping_into_a_gap_she_cannot_drop_through_leaves_her_free_to_walk_away()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko(), CrateByAWallWithAPipe(), new Vector3(0, 11, 21), MathF.PI);
        d.Run(Move(South), 24).Run(Move(South, jump: true), 1);
        d.RunUntil(Move(South), c => !c.OnFloor, limit: 20);
        d.RunUntil(Move(South), c => c.OnFloor, limit: 120);
        int falls = 0;
        bool wasOnFloor = true;
        for (int i = 0; i < 120; i++)   // the landing, then standing still
        {
            d.Run(MovementIntent.None, 1);
            if (wasOnFloor && !d.Controller.OnFloor) falls++;
            wasOnFloor = d.Controller.OnFloor;
        }
        Assert.Equal(0, falls);
        Assert.Equal(11, d.Controller.Position.Y);
        d.Run(Move(North), 60);
        Assert.True(d.Controller.OnFloor);
        Assert.True(d.Controller.Position.Z > 8, $"still at z {d.Controller.Position.Z}");
    }

    [Fact]
    public void Wedged_in_a_narrowing_slot_with_no_floor_in_reach_she_is_moved_out_and_falls_on()
    {
        // A slot 7.4 wide and 6 long between a wall and a tall block, narrowed to 5 by two pipes 20 above the floor:
        // dropped into it from the block top, her body comes to rest on the pipes with nothing under her feet and no
        // floor within R-Perch's reach. Before R-Unwedge she hung there in the air for good.
        var world = BoxCollisionWorld.Flat()
            .Add(new Vector3(-3, 0, 0), new Vector3(3, 40, 10))
            .Add(new Vector3(-3, 0, -17.4f), new Vector3(3, 60, -7.4f))
            .Add(new Vector3(-3, 18, -1.2f), new Vector3(3, 20, 0))
            .Add(new Vector3(-3, 18, -7.4f), new Vector3(3, 20, -6.2f));
        var d = new ControllerDriver(MoveAnimations.Konoko(), world, new Vector3(0, 40, 4), MathF.PI);
        d.Run(Move(South), 8).Run(Move(South, jump: true), 1);
        d.RunUntil(Move(South), c => !c.OnFloor, limit: 30);
        int air = d.RunUntil(MovementIntent.None, c => c.OnFloor, limit: 400);
        Assert.True(air < 200, $"hung in the air for {air} ticks");
        Assert.True(d.Controller.Position.Y < 1 || d.Controller.Position.Y > 39, $"landed at {d.Controller.Position}");
    }

    [Fact]
    public void A_jump_onto_a_higher_ledge_never_rides_its_edge_in_the_air()
    {
        // Running jumps from many run-ups onto a ledge 11 high: whenever the falling body rests on the ledge (its
        // capsule bottom on the edge, the feet below the top), she lands on it at once, with no slide in the air (the
        // tick that reaches the edge may end before the fall is fully stopped).
        for (float start = -40; start <= -20; start += 0.25f)
        {
            var ledge = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 0), new Vector3(50, 11, 200));
            var d = Konoko(ledge, new Vector3(0, 0, start)).Run(Move(North), 30).Run(Move(North, jump: true), 1);
            int riding = 0;
            d.RunUntil(Move(North), c =>
            {
                if (!c.OnFloor && c.LastMove.HitFloor && c.VerticalVelocity < 0) riding++;
                return c.OnFloor && c.Animation.Type != AnimationType.Jump;
            });
            Assert.True(riding <= 1, $"run-up from z {start}: {riding} ticks resting on the edge in the air");
        }
    }

    [Fact]
    public void Facing_is_frozen_in_the_air()
    {
        var d = Konoko().Run(Jump, 8);
        float facing = d.Controller.Facing;
        d.Run(Move(West, jump: true), 20);
        Assert.False(d.Controller.OnFloor);
        Assert.Equal(facing, d.Controller.Facing);
    }
}
