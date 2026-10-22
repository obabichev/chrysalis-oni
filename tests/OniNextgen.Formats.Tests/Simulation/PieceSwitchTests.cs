using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class PieceSwitchTests
{
    private static readonly PieceKey Door = new(PieceKind.Door, 7233), Group = new(PieceKind.Group, 101),
        Blocker = new(PieceKind.Group, 2010), GroupGlass = new(PieceKind.Glass, 4), LooseGlass = new(PieceKind.Glass, 5);

    private sealed class Recorder : ILevelPieces
    {
        public readonly List<(PieceKey Key, bool Visible, bool Solid)> Calls = new();
        public void SetPiece(PieceKey key, bool visible, bool solid) => Calls.Add((key, visible, solid));
    }

    [Fact]
    public void Every_piece_starts_drawn_and_solid_except_doors_which_are_passable()
    {
        var target = new Recorder();
        var pieces = new PieceSwitch(LevelPiecesTests.Build(), target);

        Assert.Equal(new[]
        {
            (Door, true, false), (Group, true, true), (Blocker, true, true), (GroupGlass, true, true), (LooseGlass, true, true),
        }, target.Calls);
        Assert.Equal(PieceHide.DoorPassable, pieces.Reasons(Door));
        Assert.Empty(pieces.DrainChanged());
    }

    [Fact]
    public void Any_hiding_reason_hides_and_passable_keeps_it_drawn()
    {
        var target = new Recorder();
        var pieces = new PieceSwitch(LevelPiecesTests.Build(), target);
        target.Calls.Clear();

        pieces.Set(LooseGlass, PieceHide.Broken, true);
        pieces.Set(LooseGlass, PieceHide.Group, true);          // a second reason: no new call
        pieces.Set(LooseGlass, PieceHide.Broken, false);        // still hidden by Group
        Assert.Equal((false, false), (pieces.Visible(LooseGlass), pieces.Solid(LooseGlass)));
        pieces.Set(LooseGlass, PieceHide.Group, false);

        pieces.Set(Door, PieceHide.DoorPassable, false);        // the door system takes over: closed = solid
        pieces.Set(Door, PieceHide.DoorOpen, true);
        pieces.Set(Group, PieceHide.DoorPassable, true);        // passable but drawn
        pieces.Set(new PieceKey(PieceKind.Group, 999), PieceHide.Group, true);   // unknown: ignored

        Assert.Equal(new[]
        {
            (LooseGlass, false, false), (LooseGlass, true, true), (Door, true, true), (Door, false, false), (Group, true, false),
        }, target.Calls);
        Assert.Equal(PieceHide.DoorOpen, pieces.Reasons(Door));
        Assert.Equal((true, false), (pieces.Visible(Group), pieces.Solid(Group)));
        Assert.Equal(new[] { LooseGlass, Door, Group }, pieces.DrainChanged());
        Assert.Empty(pieces.DrainChanged());
        Assert.False(pieces.Visible(new PieceKey(PieceKind.Group, 999)));
    }

    [Fact]
    public void Door_blocking_keeps_a_hidden_door_solid_but_not_a_group_hidden_one()
    {
        var pieces = new PieceSwitch(LevelPiecesTests.Build(), new Recorder());
        pieces.Set(Door, PieceHide.DoorPassable, false);
        pieces.Set(Door, PieceHide.DoorOpen, true);
        pieces.Set(Door, PieceHide.DoorBlocking, true);
        Assert.Equal((false, true), (pieces.Visible(Door), pieces.Solid(Door)));
        pieces.Set(Door, PieceHide.Group, true);
        Assert.False(pieces.Solid(Door));
        pieces.Set(Door, PieceHide.Group, false);
        pieces.Set(Door, PieceHide.DoorPassable, true);
        Assert.False(pieces.Solid(Door));
        pieces.Set(Door, PieceHide.DoorPassable, false);
        pieces.Set(Door, PieceHide.DoorBlocking, false);
        Assert.False(pieces.Solid(Door));
    }

    [Fact]
    public void The_start_script_hides_only_groups_that_draw_nothing()
    {
        var pieces = new PieceSwitch(LevelPiecesTests.Build(), new Recorder());

        pieces.ApplyStartGroups(new HashSet<int> { 101, 2010, 555 });

        Assert.Equal(PieceHide.Group, pieces.Reasons(Blocker));
        Assert.Equal(PieceHide.None, pieces.Reasons(Group));
        Assert.Equal(PieceHide.None, pieces.Reasons(GroupGlass));
        Assert.Equal(new[] { Blocker }, pieces.DrainChanged());
    }

    [Fact]
    public void Box_world_pieces_collide_only_while_solid_and_casts_name_them()
    {
        var world = BoxCollisionWorld.Flat();
        world.AddPiece(Door, new Box(new Vector3(10, 0, -20), new Vector3(12, 40, 20), "DOOR"));
        var pieces = new PieceSwitch(new LevelPieces(new[] { new LevelPiece(Door, new[] { 1 }, null, true) }), world);
        var shape = new CharacterShape(4, 4, 18);

        // Door pieces start passable.
        Assert.Equal(20f, world.Move(Vector3.Zero, new Vector3(20, 0, 0), shape).Position.X, 3);
        Assert.True(world.Fits(new Vector3(11, 0, 0), shape));
        Assert.Null(world.Cast(new Vector3(0, 10, 0), new Vector3(30, 10, 0)));

        pieces.Set(Door, PieceHide.DoorPassable, false);
        var move = world.Move(Vector3.Zero, new Vector3(20, 0, 0), shape);
        Assert.Equal((6f, true), (move.Position.X, move.HitWall));
        Assert.False(world.Fits(new Vector3(11, 0, 0), shape));
        var hit = world.Cast(new Vector3(0, 10, 0), new Vector3(30, 10, 0))!.Value;
        Assert.Equal(("DOOR", (PieceKey?)Door), (hit.Texture, hit.Piece));
        Assert.Equal(10f, hit.Point.X, 4);
        Assert.Null(world.Cast(new Vector3(0, -5, 0), new Vector3(0, -6, 0))!.Value.Piece);   // the static floor

        pieces.Set(Door, PieceHide.DoorOpen, true);
        Assert.True(world.Fits(new Vector3(11, 0, 0), shape));
        Assert.False(world.IsSolid(Door));
    }
}
