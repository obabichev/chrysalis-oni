using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-NoCollision: <c>chr_nocollision c 1</c> takes the level's collision and gravity away from her [L].</summary>
public class NoCollisionTests
{
    /// <summary>A floor that ends at z = 40, with a wall across it from z = 20 to 22.</summary>
    private static BoxCollisionWorld WallThenPit() => new BoxCollisionWorld()
        .Add(new Vector3(-100, -10, -100), new Vector3(100, 0, 40))
        .Add(new Vector3(-100, 0, 20), new Vector3(100, 60, 22));

    [Fact]
    public void Running_she_stops_at_the_wall_but_without_collision_she_runs_through_it_and_on_over_the_pit_at_her_height()
    {
        var blocked = new ControllerDriver(MoveAnimations.Konoko(), WallThenPit()).Run(Move(North), 90);
        Assert.InRange(blocked.Controller.Position.Z, 10, 20);

        var through = new ControllerDriver(MoveAnimations.Konoko(), WallThenPit());
        through.Controller.PassThrough = true;
        through.Run(Move(North), 150);
        Assert.True(through.Controller.Position.Z > 60, $"z {through.Controller.Position.Z}");
        Assert.Equal(0, through.Controller.Position.Y);   // no gravity: no fall into the pit
        Assert.True(through.Controller.OnFloor);

        through.Controller.PassThrough = false;   // collision back: the fall starts
        through.Run(Move(North), 30);
        Assert.True(through.Controller.Position.Y < -5, $"y {through.Controller.Position.Y}");
    }

    /// <summary>
    /// The original drops the downward part of a non-colliding character's move, and her jump's vertical speed still loses
    /// gravity [L]: a running jump rises to its peak and she hangs there, drifting on (level 13's no-grav fly-by,
    /// <c>shinatama_nograv</c>). With the vertical speed kept unchanged she rose for ever.
    /// </summary>
    [Fact]
    public void A_jump_without_collision_rises_to_its_peak_and_hangs_there_drifting_on()
    {
        var normal = new ControllerDriver(MoveAnimations.Konoko(), BoxCollisionWorld.Flat(0)).Run(Move(North), 20);
        normal.Run(Move(North, jump: true), 1).Run(Move(North), 30);
        float peak = normal.Controller.ApexY;
        Assert.InRange(peak, 5, 25);

        var through = new ControllerDriver(MoveAnimations.Konoko(), BoxCollisionWorld.Flat(0));
        through.Controller.PassThrough = true;
        through.Run(Move(North), 20).Run(Move(North, jump: true), 1).Run(Move(North), 60);
        Assert.False(through.Controller.OnFloor);
        float y = through.Controller.Position.Y, z = through.Controller.Position.Z;
        Assert.InRange(y, peak - 1, peak + 1);
        through.Idle(300);
        Assert.Equal(y, through.Controller.Position.Y, 3);   // hangs at the peak: no fall, no endless rise
        Assert.True(through.Controller.Position.Z > z + 30, $"z {z} -> {through.Controller.Position.Z}");   // the flight's momentum carries on
    }
}
