using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class TemplateTests
{
    private static InstanceRef Instance(string tag, byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add(tag, null, payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Pnta_reads_positions_after_the_bounds_header()
    {
        var r = Instance("PNTA", new PayloadWriter().At(0x3C).Int32(2).Vector3(1, 2, 3).Vector3(-4, 5.5f, 6).ToArray());
        Assert.Equal(new[] { new Vector3(1, 2, 3), new Vector3(-4, 5.5f, 6) }, Pnta.Read(r));
    }

    [Fact]
    public void Txca_reads_texture_coordinates()
    {
        var r = Instance("TXCA", new PayloadWriter().At(0x1C).Int32(2).Vector2(0, 1).Vector2(1.25f, 0.5f).ToArray());
        Assert.Equal(new[] { new Vector2(0, 1), new Vector2(1.25f, 0.5f) }, Txca.Read(r));
    }

    [Fact]
    public void Txma_reads_raw_links()
    {
        var r = Instance("TXMA", new PayloadWriter().At(0x1C).Int32(2).Int32(Link.Encode(36)).Int32(0).ToArray());
        Assert.Equal(new[] { Link.Encode(36), 0 }, Txma.Read(r));
    }

    [Fact]
    public void Agqr_reads_texture_index_from_low_16_bits()
    {
        var r = Instance("AGQR", new PayloadWriter().At(0x1C).Int32(2).UInt32(0x79).UInt32(0x75).ToArray());
        Assert.Equal(new ushort[] { 121, 117 }, Agqr.Read(r));
    }

    [Fact]
    public void Agqg_reads_quads_exactly_like_the_first_AE_warehouse_quad()
    {
        // Bytes as found in AE level1_Final.dat; OniSplit shows the same values.
        var payload = new PayloadWriter().At(0x1C).Int32(1)
            .Int32(0).Int32(1).Int32(2).Int32(3)
            .Int32(14740).Int32(14741).Int32(14737).Int32(14732)
            .UInt32(0x0087897B).UInt32(0x0085877A).UInt32(0x0085877A).UInt32(0x0086897B)
            .UInt32(0x02100000).Int32(-1)
            .ToArray();

        var quad = Assert.Single(Agqg.Read(Instance("AGQG", payload)));

        Assert.Equal(new GunkQuad(0, 1, 2, 3, 14740, 14741, 14737, 14732,
            0x0087897B, 0x0085877A, 0x0085877A, 0x0086897B,
            GunkFlags.Vertical | GunkFlags.ProjectionBit0, -1), quad);
        Assert.Equal(2, quad.Point(2));
        Assert.Equal(14732, quad.TexCoord(3));
        Assert.Equal(0x0085877Au, quad.Color(1));
    }

    [Fact]
    public void Akev_reads_links_and_bounds()
    {
        var payload = new PayloadWriter().At(0x08)
            .Int32(Link.Encode(1)).Int32(Link.Encode(2)).Int32(Link.Encode(3)).Int32(Link.Encode(4))
            .Int32(Link.Encode(5)).Int32(Link.Encode(6)).Int32(Link.Encode(7)).Int32(Link.Encode(8))
            .Int32(Link.Encode(9)).Int32(Link.Encode(10)).Int32(Link.Encode(11)).Int32(Link.Encode(12))
            .Int32(Link.Encode(13))
            .At(0x44).Int32(Link.Encode(16))
            .At(0x4C).Vector3(-2148, -400, -1638).Vector3(1053, 540, 1563)
            .At(0x80).ToArray();

        var akev = Akev.Read(Instance("AKEV", payload));

        Assert.Equal(new AkevRecord(Link.Encode(1), Link.Encode(2), Link.Encode(3), Link.Encode(4), Link.Encode(5),
            Link.Encode(8), new Vector3(-2148, -400, -1638), new Vector3(1053, 540, 1563),
            QuadGroupList: Link.Encode(11), QuadGroupIds: Link.Encode(12),
            Bnvs: Link.Encode(9), BnvSides: Link.Encode(10), Adjacencies: Link.Encode(16), BspNodes: Link.Encode(13)), akev);
    }

    [Fact]
    public void Onlv_reads_name_and_environment_link()
    {
        var payload = new PayloadWriter().At(0x08).FixedString("EnvWarehouse", 64).Int32(Link.Encode(271)).ToArray();
        Assert.Equal(new OnlvRecord("EnvWarehouse", Link.Encode(271)), Onlv.Read(Instance("ONLV", payload)));
    }

    [Fact]
    public void Onlv_reads_the_sky_box_link()
    {
        var payload = new PayloadWriter().At(0x08).FixedString("EnvSky", 64).Int32(Link.Encode(1)).At(0x5C).Int32(Link.Encode(7))
            .At(0x300).Int32(0).ToArray();
        Assert.Equal(Link.Encode(7), Onlv.Read(Instance("ONLV", payload)).SkyBox);
    }

    [Fact]
    public void Onsk_reads_faces_the_used_planets_and_stars()
    {
        var w = new PayloadWriter().At(0x08);
        for (int i = 0; i < 6; i++) w.Int32(i == 5 ? 0 : Link.Encode(10 + i));
        w.At(0x20).Int32(Link.Encode(20)).At(0x44).Int32(Link.Encode(30)).At(0x58).Int32(1).Int32(-1)
            .At(0x60).Single(1).At(0x64).Single(-6e18f).At(0x80).Single(2).At(0xA0).Single(0.25f).At(0xC0).Single(0.5f)
            .At(0xE0).Single(4).Single(1).Int32(0).Int32(69).Int32(1);
        var sky = Onsk.Read(Instance("ONSK", w.ToArray()));
        Assert.Equal(new[] { Link.Encode(10), Link.Encode(11), Link.Encode(12), Link.Encode(13), Link.Encode(14), 0 }, sky.Faces);
        Assert.Equal(new OnskPlanet(Link.Encode(20), 1, 2, 0.25f, 0.5f), Assert.Single(sky.Planets));
        Assert.Equal(Link.Encode(30), sky.Stars[0]);
        Assert.True(sky.NoSunFlare);
        Assert.Equal((4f, 1f, 0, 69), (sky.SunFlareSize, sky.SunFlareIntensity, sky.StarCount, sky.RandomSeed));
    }

    [Fact]
    public void Array_count_beyond_instance_size_throws_with_context()
    {
        var r = Instance("PNTA", new PayloadWriter().At(0x3C).Int32(1000).ToArray());
        var ex = Assert.Throws<OniFormatException>(() => Pnta.Read(r));
        Assert.StartsWith("t.dat #0 PNTA @0x3C:", ex.Message);
    }

    [Fact]
    public void Reading_with_the_wrong_parser_throws()
    {
        var r = Instance("TXCA", new PayloadWriter().At(0x1C).Int32(0).ToArray());
        var ex = Assert.Throws<OniFormatException>(() => Pnta.Read(r));
        Assert.Contains("expected PNTA, found TXCA", ex.Message);
    }

    [Fact]
    public void Reading_a_placeholder_throws()
    {
        var b = new DatFileBuilder();
        b.AddPlaceholder("PNTA", "PNTAx");
        var r = new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
        var ex = Assert.Throws<OniFormatException>(() => Pnta.Read(r));
        Assert.Contains("placeholder", ex.Message);
    }
}
