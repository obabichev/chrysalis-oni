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
}
