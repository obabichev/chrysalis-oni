using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class ControllerCoreTests
{
    [Fact]
    public void Intent_from_the_camera_makes_forward_point_into_the_screen()
    {
        AssertClose(new Vector2(0, -1), MovementIntent.FromCamera(1, 0, 0));        // camera looking along −Z
        AssertClose(new Vector2(1, 0), MovementIntent.FromCamera(0, 1, 0));         // right is +X
        AssertClose(new Vector2(-1, 0), MovementIntent.FromCamera(1, 0, MathF.PI / 2));
        AssertClose(new Vector2(0, 1), MovementIntent.FromCamera(1, 0, MathF.PI));
        Assert.Equal(1, MovementIntent.FromCamera(1, 1, 0.3f).Length(), 4);         // diagonals are not faster
        Assert.False(new MovementIntent(Vector2.Zero).Moving);
    }

    [Fact]
    public void Box_world_slides_along_walls_and_finds_the_highest_floor_under_the_feet()
    {
        var world = BoxCollisionWorld.Flat().Add(new Vector3(10, 0, -50), new Vector3(20, 30, 50));
        var shape = new CharacterShape(3.5f, 4, 17);
        var move = world.Move(new Vector3(0, 0, 0), new Vector3(10, 0, 5), shape);
        Assert.True(move.HitWall);
        AssertClose(new Vector3(6.5f, 0, 5), move.Position);

        world.Add(new Vector3(-5, 0, 10), new Vector3(5, 3, 20));
        Assert.Equal(3f, world.FindFloor(new Vector3(0, 0, 9), 4, 4));            // the square at the feet overlaps the step
        Assert.Equal(0f, world.FindFloor(new Vector3(0, 0, 8), 4, 4));
        Assert.Null(world.FindFloor(new Vector3(0, 10, 0), 4, 4));                 // nothing within 4 below
        Assert.False(world.Fits(new Vector3(12, 0, 0), shape));
        Assert.True(world.Fits(new Vector3(0, 0, 0), shape));
    }

    [Fact]
    public void It_starts_in_the_standing_idle_on_the_floor()
    {
        var c = new ControllerDriver(MoveAnimations.Konoko()).Controller;
        Assert.Contains(c.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });
        Assert.True(c.OnFloor);
        Assert.Equal(MovementMode.Standing, c.Mode);
        Assert.Equal(new CharacterShape(3.5f, 4, 1.85f * 9.32f), c.Shape);
    }

    [Fact]
    public void Placing_on_the_floor_snaps_the_feet_down_and_without_a_floor_she_is_airborne()
    {
        var world = BoxCollisionWorld.Flat(y: -2);
        var c = new CharacterController(MoveAnimations.Konoko(), new Vector3(0, 5, 0), 0);
        Assert.True(c.PlaceOnFloor(world, below: 20));
        Assert.Equal(-2f, c.Position.Y);

        var sunk = new CharacterController(MoveAnimations.Konoko(), new Vector3(0, -2.06f, 0), 0);   // placement a hair below the floor
        Assert.True(sunk.PlaceOnFloor(world, below: 20));
        Assert.Equal(-2f, sunk.Position.Y);

        var high = new CharacterController(MoveAnimations.Konoko(), new Vector3(0, 100, 0), 0);
        Assert.False(high.PlaceOnFloor(world, below: 20));
        Assert.Equal(MovementMode.Airborne, high.Mode);
    }

    [Fact]
    public void Idles_loop_through_the_lookup_and_the_choice_repeats_with_the_same_seed()
    {
        var a = new ControllerDriver(MoveAnimations.Konoko()).Idle(1000);
        var b = new ControllerDriver(MoveAnimations.Konoko()).Idle(1000);
        Assert.Equal(a.Played, b.Played);
        Assert.All(a.Played, name => Assert.Contains(name, new[] { "KONOKOidle1", "KONOKOidle2" }));
        Assert.True(a.Controller.Transitions >= 1000 / 70);
        Assert.Equal(Vector3.Zero, a.Controller.Position);
    }

    [Fact]
    public void Root_motion_moves_her_along_her_facing()
    {
        // Facing 90°: forward is +X. After the 30 start ticks she runs at 16.8 units per 19-tick cycle.
        var d = new ControllerDriver(MoveAnimations.Konoko(), facing: MathF.PI / 2).Run(Move(West), 60);
        var before = d.Controller.Position;
        d.Run(Move(West), 38);
        var travelled = d.Controller.Position - before;
        Assert.Equal(2 * 16.8f, travelled.X, 2);
        Assert.Equal(0, travelled.Z, 3);
        Assert.Equal(0, d.Controller.Position.Y);
        Assert.Equal(MovementMode.Moving, d.Controller.Mode);
        AssertClose(new Vector2(16.8f / 19, 0), d.Controller.Velocity);
    }

    [Fact]
    public void A_wall_blocks_and_she_slides_along_it()
    {
        // Running north-west into a wall at x = 10 ends up sliding north along it.
        var world = BoxCollisionWorld.Flat().Add(new Vector3(10, 0, -500), new Vector3(30, 40, 500));
        var d = new ControllerDriver(MoveAnimations.Konoko(), world, facing: MathF.PI / 4)
            .Run(Move(Vector2.Normalize(new Vector2(1, 1))), 200);
        Assert.Equal(10 - 3.5f, d.Controller.Position.X, 3);
        Assert.True(d.Controller.Position.Z > 40);
        Assert.True(d.Controller.OnFloor);
    }

    [Fact]
    public void She_steps_onto_ledges_up_to_the_step_height_and_not_higher()
    {
        var kerb = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 3.5f, 500));
        var up = new ControllerDriver(MoveAnimations.Konoko(), kerb).Run(Move(North), 120);
        Assert.Equal(3.5f, up.Controller.Position.Y);
        Assert.True(up.Controller.Position.Z > 30);

        var box = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 4.5f, 500));
        var blocked = new ControllerDriver(MoveAnimations.Konoko(), box).Run(Move(North), 120);
        Assert.Equal(0f, blocked.Controller.Position.Y);
        Assert.Equal(20 - 3.5f, blocked.Controller.Position.Z, 3);
    }

    [Fact]
    public void The_same_inputs_give_the_same_result()
    {
        var script = Enumerable.Range(0, 600).Select(i => i % 200 < 120
            ? Move(new Vector2(MathF.Sin(i * 0.05f), MathF.Cos(i * 0.05f)), sprint: i % 300 > 150, jump: i % 97 == 0)
            : MovementIntent.None).ToList();
        CharacterController Play()
        {
            var d = new ControllerDriver(MoveAnimations.Konoko(), BoxCollisionWorld.Flat().Add(new Vector3(30, 0, -100), new Vector3(40, 50, 100)));
            foreach (var intent in script) d.Run(intent, 1);
            return d.Controller;
        }
        var a = Play();
        var b = Play();
        Assert.Equal(a.Position, b.Position);
        Assert.Equal(a.Facing, b.Facing);
        Assert.Equal(a.Animation.Name, b.Animation.Name);
        Assert.Equal(a.Frame, b.Frame);
        Assert.Equal(a.Transitions, b.Transitions);
    }

    [Fact]
    public void Holding_a_direction_starts_running_through_the_start_steps()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 100);
        Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrunstart", "KONOKOrun_rt", "KONOKOrun_lt", "KONOKOrun_rt", "KONOKOrun_lt" },
            d.Sequence().Take(6));
        Assert.Equal(Enumerable.Repeat("KONOKOrun1stepa", 13), d.Played.Take(13));   // 13 atomic frames
        Assert.Equal("KONOKOrunstart", d.Played[13]);
    }

    [Fact]
    public void Releasing_in_the_atomic_first_step_waits_for_it_then_takes_one_step_to_stop()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 3).Idle(40);
        Assert.Equal(Enumerable.Repeat("KONOKOrun1stepa", 13), d.Played.Take(13));
        Assert.Equal("KONOKOrun1stepb", d.Played[13]);
        Assert.Contains(d.Played[^1], new[] { "KONOKOidle1", "KONOKOidle2" });
    }

    [Fact]
    public void Releasing_while_running_stops_at_once_through_the_stop_shortcut()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 40).Idle(1);
        var c = d.Controller;
        Assert.Equal("KONOKOrunstop", c.Animation.ShortName);
        Assert.Equal(10, c.BlendLength);
        Assert.Equal(1, c.Frame);
        d.Idle(19);
        Assert.Equal("KONOKOrunstop", c.Animation.ShortName);   // nothing pressed: the stop is not interrupted (R-Passive)
        Assert.Equal(AnimationState.Standing, c.State);
        d.Idle(1);
        Assert.Contains(c.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });
    }

    [Fact]
    public void Root_velocity_blends_from_the_outgoing_animation_over_the_blend_length()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 40);
        float running = 16.8f / 19, stopping = 7.0f / 20;
        d.Idle(1);
        Assert.Equal(running + (stopping - running) * 1 / 10f, d.Controller.Velocity.Y, 4);
        d.Idle(9);
        Assert.Equal(stopping, d.Controller.Velocity.Y, 4);
    }

    internal static void AssertClose(Vector2 expected, Vector2 actual, float tolerance = 1e-3f) =>
        Assert.True(Vector2.Distance(expected, actual) < tolerance, $"expected {expected}, got {actual}");

    internal static void AssertClose(Vector3 expected, Vector3 actual, float tolerance = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) < tolerance, $"expected {expected}, got {actual}");
}
