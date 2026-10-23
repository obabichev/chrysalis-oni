using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelNavigationTests
{
    [Fact]
    public void Short_runs_take_one_byte_and_a_zero_run_reads_the_next_byte()
    {
        // 3 × clear, 2 × impassable, then a 20-cell run of near-wall in two bytes.
        var cells = NavGridCodec.Decode(new byte[] { 0x30, 0x29, 0x01, 20 }, 25);
        Assert.Equal(new[] { NavCellType.Clear, NavCellType.Clear, NavCellType.Clear, NavCellType.Impassable, NavCellType.Impassable },
            cells[..5]);
        Assert.All(cells[5..], c => Assert.Equal(NavCellType.NearWall, c));
    }

    [Fact]
    public void Decoding_rejects_grids_of_the_wrong_size()
    {
        Assert.Throws<OniFormatException>(() => NavGridCodec.Decode(new byte[] { 0x30 }, 4));
        Assert.Throws<OniFormatException>(() => NavGridCodec.Decode(new byte[] { 0x50 }, 4));
        Assert.Throws<OniFormatException>(() => NavGridCodec.Decode(new byte[] { 0x07 }, 4));
    }

    [Fact]
    public void Encoding_round_trips_and_splits_runs_at_255()
    {
        var cells = Enumerable.Repeat(NavCellType.Clear, 300).Concat(Enumerable.Repeat(NavCellType.Stairs, 15))
            .Append(NavCellType.Danger).ToArray();
        var bytes = NavGridCodec.Encode(cells);
        Assert.Equal(new byte[] { 0x00, 255, 0x00, 45, 0xF7, 0x18 }, bytes);
        Assert.Equal(cells, NavGridCodec.Decode(bytes, cells.Length));
    }

    [Fact]
    public void Cell_costs_follow_the_type_order()
    {
        Assert.Equal(1f, NavCells.Cost(NavCellType.Clear));
        Assert.Equal(2f, NavCells.Cost(NavCellType.NearWall));
        Assert.Equal(3.5f, NavCells.Cost(NavCellType.SemiPassable));
        Assert.Equal(20f, NavCells.Cost(NavCellType.Stairs));
        Assert.Equal(400f, NavCells.Cost(NavCellType.Danger));
        Assert.Equal(1000f, NavCells.Cost(NavCellType.Impassable));
        Assert.Equal(1000f, NavCells.Cost((NavCellType)12));
    }

    [Fact]
    public void Akva_akba_and_akaa_fields_are_read_at_their_offsets()
    {
        var dat = new DatFileBuilder();
        dat.Add("AKVA", null, new PayloadWriter().At(0x1C).Int32(1).At(0x20)
            .Int32(7).Int32(0).Int32(0).Int32(6).Int32(-1).Int32(-1).Int32(-1)
            .Int32(59).Int32(61).UInt32(0x4AA7C0).Int32(727).Single(4)
            .Vector3(-502, 0, -675).Vector3(-285, 47, -450)
            .Int16(-2).Int16(-3).Int32(0).Int32(0).Int32(0).Int32(0)
            .Int32(5).Vector3(0, 0.848f, 0.53f).Single(202.46f).Single(39.856f).ToArray());
        dat.Add("AKBA", null, new PayloadWriter().At(0x1C).Int32(1).At(0x20)
            .UInt32(0x80000001).Int32(3).Int32(5).Int32(0).Int32(0).Int32(0).Int32(0).ToArray());
        dat.Add("AKAA", null, new PayloadWriter().At(0x1C).Int32(1).At(0x20).Int32(161).Int32(31825).Int32(0).ToArray());
        var file = InstanceFile.Parse("nav.dat", dat.Build());

        var bnv = Assert.Single(Akva.Read(new InstanceRef(file, 0)));
        Assert.Equal(7, bnv.BspRoot);
        Assert.Equal((0, 6), (bnv.FirstSide, bnv.EndSide));
        Assert.Equal((59, 61, 0x4AA7C0u, 727, 4f), (bnv.GridX, bnv.GridZ, bnv.GridOffset, bnv.GridSize, bnv.CellSize));
        Assert.Equal(new Vector3(-502, 0, -675), bnv.Min);
        Assert.Equal(new Vector3(-285, 47, -450), bnv.Max);
        Assert.Equal((-2, -3), ((int)bnv.GridOriginX, (int)bnv.GridOriginZ));
        Assert.Equal(BnvFlags.Room | BnvFlags.Stairs, bnv.Flags);
        Assert.Equal(new Vector4(0, 0.848f, 0.53f, 202.46f), bnv.StairPlane);
        Assert.Equal(39.856f, bnv.StairHeight);

        Assert.Equal(new BnvSide(0x80000001, 3, 5), Assert.Single(Akba.Read(new InstanceRef(file, 1))));
        Assert.Equal(new BnvAdjacency(161, 31825, 0), Assert.Single(Akaa.Read(new InstanceRef(file, 2))));
    }

    [Fact]
    public void Rooms_get_their_grid_origin_and_connections_by_quad_kind()
    {
        // Two BNVs side by side; BNV 0 connects to BNV 1 through a ghost, a door and a stair quad, BNV 1 back through the ghost.
        var points = new[]
        {
            new Vector3(10, 30, 0), new Vector3(10, 0, 0), new Vector3(10, 0, 20), new Vector3(10, 30, 20),
        };
        GunkQuad Quad(GunkFlags flags) => new(0, 1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, flags, -1);
        var env = new EnvironmentData(points, Array.Empty<Vector2>(),
            new[] { Quad(GunkFlags.Vertical), Quad(GunkFlags.Ghost), Quad(GunkFlags.Ghost | GunkFlags.DoorFrame), Quad(GunkFlags.StairsUp) },
            Array.Empty<ushort>());
        var grid = NavGridCodec.Encode(Enumerable.Range(0, 7 * 9).Select(i => (NavCellType)(i % 10)).ToArray());
        var raw = new byte[16].Concat(grid).ToArray();
        var bnvs = new[]
        {
            new BnvRecord(0, 0, 0, 1, -1, -1, 7, 9, 16, grid.Length, 4f, new Vector3(-8, 0, 0), new Vector3(10, 30, 20),
                -2, -2, 0, BnvFlags.Room, Vector4.Zero, 0),
            new BnvRecord(0, 1, 1, 2, -1, -1, 0, 0, 0, 0, 4f, new Vector3(10, 0, 0), new Vector3(30, 30, 20),
                -2, -2, 1, BnvFlags.Room | BnvFlags.SimplePathfinding, Vector4.Zero, 0),
        };
        var sides = new[] { new BnvSide(0, 0, 4), new BnvSide(0, 4, 5) };
        var adjacencies = new[]
        {
            new BnvAdjacency(1, 1, 0), new BnvAdjacency(1, 2, 0), new BnvAdjacency(1, 3, 0), new BnvAdjacency(1, 0, 0),
            new BnvAdjacency(0, 1, 0),
        };

        var nav = NavigationLoader.Build(bnvs, sides, adjacencies, env, (o, n) => raw.AsSpan((int)o, n).ToArray());

        Assert.Equal(2, nav.Rooms.Count);
        var g = nav.Rooms[0].Grid!;
        Assert.Equal((7, 9), (g.Width, g.Depth));
        Assert.Equal(new Vector2(-16, -8), g.Origin);
        Assert.Equal(new Vector2(-16, -8), g.CellCentre(0, 0));    // the origin is cell (0, 0)'s centre
        Assert.Equal(new Vector2(-12, 4), g.CellCentre(1, 3));
        Assert.Equal(NavCellType.Stairs, g[0, 1]);    // row-major: cell 7
        Assert.True(g.TryCellAt(new Vector2(-14.1f, -5.9f), out int x, out int z));
        Assert.Equal((0, 1), (x, z));
        Assert.True(g.TryCellAt(new Vector2(-17.9f, 25.9f), out x, out z));
        Assert.Equal((0, 8), (x, z));
        Assert.False(g.TryCellAt(new Vector2(-18.1f, 0), out _, out _));
        Assert.False(g.TryCellAt(new Vector2(10.1f, 0), out _, out _));
        Assert.Null(nav.Rooms[1].Grid);
        Assert.Equal(7 * 9, nav.CellCount);

        // The plain wall quad (index 0) is not a connection.
        Assert.Equal(new[] { NavConnectionKind.Ghost, NavConnectionKind.Door, NavConnectionKind.Stairs },
            nav.Rooms[0].Connections.Select(c => nav.Connections[c].Kind));
        var back = nav.Connections[Assert.Single(nav.Rooms[1].Connections)];
        Assert.Equal((1, 0, 1), (back.From, back.To, back.Quad));
        Assert.Equal(new Vector3(10, 0, 0), back.EdgeA);
        Assert.Equal(new Vector3(10, 0, 20), back.EdgeB);
        Assert.Equal(20f, back.Width);
        Assert.Equal(new Vector3(10, 0, 10), back.Midpoint);
    }
}
