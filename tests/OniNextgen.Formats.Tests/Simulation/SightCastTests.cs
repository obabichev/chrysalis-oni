using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-SightGeometry: AI sight passes glass, stops at walls and closed doors; shots still stop at glass.</summary>
public class SightCastTests
{
    private static readonly Vector3 Eye = new(0, 15, 0);
    private static readonly Vector3 Target = new(0, 15, 100);

    /// <summary>A floor, a glass pane at z 50 and a wall at z 80.</summary>
    private static BoxCollisionWorld GlassThenWall() => BoxCollisionWorld.Flat()
        .Add(new Vector3(-20, 0, 49.9f), new Vector3(20, 30, 50.1f), "GLASS", seeThrough: true)
        .Add(new Vector3(-20, 0, 80), new Vector3(20, 30, 82), "WALL");

    [Fact]
    public void Cast_sight_passes_see_through_boxes()
    {
        var hit = GlassThenWall().CastSight(Eye, Target);
        Assert.NotNull(hit);
        Assert.Equal(80, hit.Value.Point.Z, 3);
        Assert.Equal("WALL", hit.Value.Texture);
        Assert.Null(GlassThenWall().CastSight(Eye, new Vector3(0, 15, 70)));   // only glass in between
    }

    [Fact]
    public void Cast_still_stops_at_see_through_boxes()
    {
        var hit = GlassThenWall().Cast(Eye, Target);
        Assert.NotNull(hit);
        Assert.Equal(49.9f, hit.Value.Point.Z, 3);
        Assert.Equal("GLASS", hit.Value.Texture);
        Assert.False(new Box(Vector3.Zero, Vector3.One).SeeThrough);   // boxes block sight by default
    }

    [Fact]
    public void A_closed_door_piece_blocks_sight_until_it_is_not_solid()
    {
        var door = new PieceKey(PieceKind.Door, 7);
        var pane = new PieceKey(PieceKind.Glass, 3);
        var world = BoxCollisionWorld.Flat()
            .AddPiece(door, new Box(new Vector3(-20, 0, 39.5f), new Vector3(20, 30, 40.5f), "DOOR"))
            .AddPiece(pane, new Box(new Vector3(-20, 0, 59.9f), new Vector3(20, 30, 60.1f), "GLASS", SeeThrough: true));

        var hit = world.CastSight(Eye, Target);
        Assert.Equal(door, hit?.Piece);
        Assert.Equal(39.5f, hit!.Value.Point.Z, 3);

        world.SetPiece(door, visible: true, solid: false);      // the door opened
        Assert.Null(world.CastSight(Eye, Target));              // the pane is see-through
        Assert.Equal(pane, world.Cast(Eye, Target)?.Piece);     // but stops shots
    }

    [Fact]
    public void Default_cast_sight_is_the_shot_cast()
    {
        ICollisionWorld world = new ShotsOnly(GlassThenWall());
        Assert.Equal(world.Cast(Eye, Target), world.CastSight(Eye, Target));
        Assert.Equal(49.9f, world.CastSight(Eye, Target)!.Value.Point.Z, 3);
    }

    /// <summary>A collision world that implements only the shot cast (as the 5a ones did).</summary>
    private sealed class ShotsOnly(BoxCollisionWorld inner) : ICollisionWorld
    {
        public CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape) => inner.Move(feet, delta, shape);
        public float? FindFloor(Vector3 feet, float above, float below) => inner.FindFloor(feet, above, below);
        public bool Fits(Vector3 feet, CharacterShape shape) => inner.Fits(feet, shape);
        public SurfaceHit? Cast(Vector3 from, Vector3 to) => inner.Cast(from, to);
    }
}
