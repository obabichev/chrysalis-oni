using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The walk harness's way over the level's geometry (<see cref="GeoRoute"/>), on box worlds.</summary>
public class GeoRouteTests
{
    private static readonly CharacterShape Body = new(3.5f, 4, 18);
    private const float StepUp = 4, SafeDrop = 45;

    private static List<Vector3>? Find(BoxCollisionWorld level, Vector3 goal, Func<Vector3, bool>? safe = null) =>
        GeoRoute.Find(level, Body, StepUp, SafeDrop, Vector3.Zero, goal, 4, safe ?? (_ => true), out _);

    [Fact]
    public void It_walks_across_the_floor()
    {
        var way = Find(BoxCollisionWorld.Flat(), new Vector3(0, 0, 80));
        Assert.NotNull(way);
        Assert.All(way!, p => Assert.Equal(0, p.Y));
        Assert.InRange(new Vector2(way![^1].X, way[^1].Z - 80).Length(), 0, 4);
    }

    [Fact]
    public void It_jumps_onto_a_ledge_a_jump_reaches_and_not_onto_a_higher_one()
    {
        // A wall across the floor at z 40…60 whose top is the goal's floor: 12 units high (a jump) or 30 (none).
        var low = BoxCollisionWorld.Flat().Add(new Vector3(-500, 0, 40), new Vector3(500, 12, 60));
        var way = Find(low, new Vector3(0, 12, 50));
        Assert.NotNull(way);
        Assert.Equal(12, way![^1].Y);
        var high = BoxCollisionWorld.Flat().Add(new Vector3(-500, 0, 40), new Vector3(500, 30, 60));
        Assert.Null(Find(high, new Vector3(0, 30, 50)));
    }

    [Fact]
    public void It_goes_round_a_deep_pit_and_never_through_a_spot_that_is_not_safe()
    {
        // Two floors with a pit between them (z 30…50, its bottom 100 down) except a bridge at x 60…80.
        var level = new BoxCollisionWorld()
            .Add(new Vector3(-200, -10, -50), new Vector3(200, 0, 30))
            .Add(new Vector3(-200, -10, 50), new Vector3(200, 0, 150))
            .Add(new Vector3(-200, -110, 30), new Vector3(200, -100, 50))
            .Add(new Vector3(60, -10, 30), new Vector3(80, 0, 50));
        var way = Find(level, new Vector3(0, 0, 100));
        Assert.NotNull(way);
        Assert.All(way!, p => Assert.True(p.Y > -1, $"{p}"));
        Assert.Contains(way!, p => p.Z is > 30 and < 50 && p.X is >= 60 and <= 80);
        // The bridge is not safe (a volume that kills lies below it): no way.
        Assert.Null(Find(level, new Vector3(0, 0, 100), p => !(p.X is >= 56 and <= 84 && p.Z is > 26 and < 54)));
    }
}
