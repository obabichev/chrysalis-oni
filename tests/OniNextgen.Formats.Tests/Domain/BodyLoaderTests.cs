using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class BodyLoaderTests
{
    private static TriaEntry[] Links(int[] parents)
    {
        var payload = CharacterPayloads.TriaPayload(parents);
        var b = new DatFileBuilder();
        b.Add("TRIA", null, payload);
        return Tria.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));
    }

    [Fact]
    public void Parents_come_from_child_and_sibling_links_not_the_parent_byte()
    {
        var links = Links(CharacterPayloads.StandardParents);
        Assert.All(links, l => Assert.Equal(0xDE, l.Parent));
        Assert.Equal(CharacterPayloads.StandardParents, BodyLoader.ParentsFromLinks(links, "t"));
    }

    [Fact]
    public void Shoulders_hang_off_the_neck()
    {
        var parents = BodyLoader.ParentsFromLinks(Links(CharacterPayloads.StandardParents), "t");
        Assert.Equal((int)Bone.Neck, parents[(int)Bone.LeftShoulder]);
        Assert.Equal((int)Bone.Neck, parents[(int)Bone.RightShoulder]);
    }

    [Fact]
    public void A_part_that_is_never_linked_is_a_format_error()
    {
        var links = Links(CharacterPayloads.StandardParents);
        links[(int)Bone.Mid] = links[(int)Bone.Mid] with { FirstChild = 0 };   // cuts the chain at the abdomen
        var ex = Assert.Throws<OniFormatException>(() => BodyLoader.ParentsFromLinks(links, "t.dat #3 TRIA"));
        Assert.Equal("t.dat #3 TRIA: part 8 is not reachable from the pelvis", ex.Message);
    }

    [Fact]
    public void A_sibling_loop_is_a_format_error()
    {
        var links = Links(CharacterPayloads.StandardParents);
        links[(int)Bone.LeftFoot] = links[(int)Bone.LeftFoot] with { Sibling = (byte)Bone.LeftCalf };
        var ex = Assert.Throws<OniFormatException>(() => BodyLoader.ParentsFromLinks(links, "t"));
        Assert.Contains("linked more than once", ex.Message);
    }

    [Fact]
    public void Loads_the_highest_detail_slot_with_offsets_hierarchy_and_meshes()
    {
        var b = new DatFileBuilder();
        int trbs = CharacterPayloads.AddBody(b, "TRBStest_body");
        var file = InstanceFile.Parse("t.dat", b.Build());

        var body = BodyLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trbs));

        Assert.Equal("TRBStest_body", body.Name);
        Assert.Equal(CharacterPayloads.StandardParents, body.Parts.Select(p => p.Parent));
        Assert.Equal(CharacterPayloads.StandardOffsets, body.Parts.Select(p => p.Offset));
        Assert.Equal("left_biceps", body.Parts[(int)Bone.LeftArm].Name);
        Assert.Equal(38, body.TriangleCount);
        var rest = body.RestPositions();
        Assert.Equal(new Vector3(4, 0, 1), rest[(int)Bone.LeftFoot]);
        Assert.Equal(new Vector3(8, 0, 0), rest[(int)Bone.Head]);
    }

    [Fact]
    public void A_missing_detail_slot_is_a_format_error()
    {
        var b = new DatFileBuilder();
        b.Add("TRBS", "TRBSempty", new PayloadWriter().At(0x20).ToArray());
        var file = InstanceFile.Parse("t.dat", b.Build());
        var ex = Assert.Throws<OniFormatException>(() => BodyLoader.Load(new LevelFiles(file, file), new InstanceRef(file, 0)));
        Assert.Equal("t.dat #0 TRBS: detail level 4 (TRCM) link is missing or unresolved", ex.Message);
    }
}
