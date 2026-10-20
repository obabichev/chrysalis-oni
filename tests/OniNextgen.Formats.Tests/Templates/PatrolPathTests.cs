using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class PatrolPathTests
{
    /// <summary>A PATR object: header, name, point count, patrol id, return-to-nearest, then the points, padded to 4.</summary>
    public static byte[] Patr(uint id, string name, int patrolId, bool returnToNearest, byte[] points, int count, int pad = -1)
    {
        var d = LevelObjectPayloads.Object(ScriptCharacterReaders.Path, id, Vector3.Zero, Vector3.Zero, ScriptCharacterReaders.PathHeaderSize);
        System.Text.Encoding.Latin1.GetBytes(name).CopyTo(d, 0x24);
        BitConverter.GetBytes(count).CopyTo(d, 0x44);
        BitConverter.GetBytes((short)patrolId).CopyTo(d, 0x48);
        BitConverter.GetBytes((short)(returnToNearest ? 1 : 0)).CopyTo(d, 0x4A);
        var all = d.Concat(points).ToList();
        if (pad < 0) pad = (4 - all.Count % 4) % 4;
        all.AddRange(new byte[pad]);
        return all.ToArray();
    }

    /// <summary>One point: int32 type then the payload bytes.</summary>
    public static byte[] Point(PathPointType type, params byte[][] payload) =>
        BitConverter.GetBytes((int)type).Concat(payload.SelectMany(p => p)).ToArray();

    private static byte[] S(short v) => BitConverter.GetBytes(v);
    private static byte[] I(int v) => BitConverter.GetBytes(v);
    private static byte[] F(float v) => BitConverter.GetBytes(v);

    private static ObjcObject Obj(byte[] data) => Objc.Parse(PlacementPayloads.ObjectList(data), "t").Objects[0];

    [Fact]
    public void Every_point_type_reads_its_payload_in_stored_order()
    {
        var points = new[]
        {
            Point(PathPointType.MoveToFlag, S(11)),
            Point(PathPointType.Stop),
            Point(PathPointType.Pause, I(300)),
            Point(PathPointType.LookAtFlag, S(12)),
            Point(PathPointType.LookAtPoint, F(1), F(2), F(3)),
            Point(PathPointType.MoveAndFaceFlag, S(13)),
            Point(PathPointType.Loop),
            Point(PathPointType.MovementMode, I((int)PathMovementMode.Run)),
            Point(PathPointType.MoveToPoint, F(4), F(5), F(6)),
            Point(PathPointType.LockFacing, I(2)),
            Point(PathPointType.MoveThroughFlag, S(14), F(7.5f)),
            Point(PathPointType.MoveThroughPoint, F(8), F(9), F(10), F(2.5f)),
            Point(PathPointType.StopLooking),
            Point(PathPointType.FreeFacing),
            Point(PathPointType.GlanceAtFlagFor, S(15), I(90)),
            Point(PathPointType.MoveNearFlag, S(16), F(20)),
            Point(PathPointType.LoopFrom, I(2)),
            Point(PathPointType.Scan, S(120), F(45)),
            Point(PathPointType.StopScanning),
            Point(PathPointType.Guard, S(600), S(40), F(60)),
            Point(PathPointType.StartScript, S(300)),
            Point(PathPointType.WaitScript, S(7000)),
            Point(PathPointType.IgnorePlayer, new byte[] { 1 }),
            Point(PathPointType.FaceToFlagAndFire, S(17), S(240), F(5)),
        };

        var path = ScriptCharacterReaders.ReadPath(Obj(Patr(9000, "all_types", 7, true, points.SelectMany(p => p).ToArray(), points.Length)), "t");

        Assert.Equal((9000u, "all_types", 7, true), (path.ObjectId, path.Name, path.PatrolId, path.ReturnToNearest));
        Assert.Equal(new PathPoint[]
        {
            new(PathPointType.MoveToFlag, Flag: 11),
            new(PathPointType.Stop),
            new(PathPointType.Pause, Frames: 300),
            new(PathPointType.LookAtFlag, Flag: 12),
            new(PathPointType.LookAtPoint, Point: new Vector3(1, 2, 3)),
            new(PathPointType.MoveAndFaceFlag, Flag: 13),
            new(PathPointType.Loop),
            new(PathPointType.MovementMode, Value: (int)PathMovementMode.Run),
            new(PathPointType.MoveToPoint, Point: new Vector3(4, 5, 6)),
            new(PathPointType.LockFacing, Value: 2),
            new(PathPointType.MoveThroughFlag, Flag: 14, Distance: 7.5f),
            new(PathPointType.MoveThroughPoint, Point: new Vector3(8, 9, 10), Distance: 2.5f),
            new(PathPointType.StopLooking),
            new(PathPointType.FreeFacing),
            new(PathPointType.GlanceAtFlagFor, Flag: 15, Frames: 90),
            new(PathPointType.MoveNearFlag, Flag: 16, Distance: 20),
            new(PathPointType.LoopFrom, Value: 2),
            new(PathPointType.Scan, Frames: 120, Angle: 45),
            new(PathPointType.StopScanning),
            new(PathPointType.Guard, Flag: 40, Frames: 600, Angle: 60),
            new(PathPointType.StartScript, Value: 300),
            new(PathPointType.WaitScript, Value: 7000),
            new(PathPointType.IgnorePlayer, Value: 1),
            new(PathPointType.FaceToFlagAndFire, Flag: 17, Frames: 240, Angle: 5),
        }, path.Points);
    }

    [Fact]
    public void A_guard_point_stores_its_frames_before_its_flag()
    {
        var bytes = Point(PathPointType.Guard, new byte[] { 0x58, 0x02, 0x28, 0x00, 0x00, 0x00, 0x70, 0x42 });

        var path = ScriptCharacterReaders.ReadPath(Obj(Patr(1, "g", 1, false, bytes, 1)), "t");

        Assert.Equal(new PathPoint(PathPointType.Guard, Flag: 40, Frames: 600, Angle: 60), Assert.Single(path.Points));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_path_with_up_to_three_zero_bytes_after_its_points_decodes_exactly(int pad)
    {
        // 0x4C header + a 5-byte IgnorePlayer point: the object holds 81 bytes before padding.
        var data = Patr(1, "p", 1, false, Point(PathPointType.IgnorePlayer, new byte[] { 1 }), 1, pad);
        var o = new ObjcObject(ScriptCharacterReaders.Path, 1, 0, Vector3.Zero, Vector3.Zero, data);

        var path = ScriptCharacterReaders.ReadPath(o, "t");

        Assert.Equal(new PathPoint(PathPointType.IgnorePlayer, Value: 1), Assert.Single(path.Points));
    }

    [Fact]
    public void Leftover_bytes_truncated_points_and_unknown_types_are_format_errors()
    {
        ObjcObject Raw(byte[] data) => new(ScriptCharacterReaders.Path, 1, 0, Vector3.Zero, Vector3.Zero, data);
        var one = Point(PathPointType.MoveToFlag, S(3));

        Assert.Contains("4 unread bytes", Assert.Throws<OniFormatException>(() =>
            ScriptCharacterReaders.ReadPath(Raw(Patr(1, "p", 1, false, one, 1, 4)), "t")).Message);
        var nonZero = Patr(1, "p", 1, false, one, 1, 2);
        nonZero[^1] = 7;
        Assert.Contains("unread bytes", Assert.Throws<OniFormatException>(() => ScriptCharacterReaders.ReadPath(Raw(nonZero), "t")).Message);
        Assert.Contains("runs past", Assert.Throws<OniFormatException>(() =>
            ScriptCharacterReaders.ReadPath(Raw(Patr(1, "p", 1, false, one, 2, 0)), "t")).Message);
        Assert.Contains("unknown type 24", Assert.Throws<OniFormatException>(() =>
            ScriptCharacterReaders.ReadPath(Raw(Patr(1, "p", 1, false, I(24), 1)), "t")).Message);
        Assert.Contains("expected PATR", Assert.Throws<OniFormatException>(() => ScriptCharacterReaders.ReadPath(
            new ObjcObject(ScriptCharacterReaders.Neutral, 1, 0, Vector3.Zero, Vector3.Zero, new byte[0x100]), "t")).Message);
    }

    [Fact]
    public void Point_sizes_follow_the_survey_table()
    {
        var sizes = Enum.GetValues<PathPointType>().Select(t => ScriptCharacterReaders.PointSize(t)).ToArray();

        Assert.Equal(new int?[] { 2, 0, 4, 2, 12, 2, 0, 4, 12, 4, 6, 16, 0, 0, 6, 6, 4, 6, 0, 8, 2, 2, 1, 8 }, sizes);
        Assert.Null(ScriptCharacterReaders.PointSize((PathPointType)24));
    }
}
