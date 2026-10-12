using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class BodyTemplateTests
{
    private static InstanceRef Instance(string tag, byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add(tag, null, payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Trbs_reads_five_detail_links_lowest_first()
    {
        var payload = new PayloadWriter().At(0x08).Int32(Link.Encode(1)).Int32(Link.Encode(1)).Int32(Link.Encode(2))
            .Int32(Link.Encode(3)).Int32(Link.Encode(4)).At(0x20).ToArray();
        Assert.Equal(new[] { Link.Encode(1), Link.Encode(1), Link.Encode(2), Link.Encode(3), Link.Encode(4) },
            Trbs.Read(Instance("TRBS", payload)));
    }

    [Fact]
    public void Trcm_reads_count_and_links_after_the_source_name()
    {
        var payload = new PayloadWriter().At(0x0C).UInt16(19).UInt16(0xDEAD).FixedString("Kon002_xhigh.mme", 64)
            .UInt32(0xDEADDEAD).UInt32(0xDEADDEAD).UInt32(0xDEADDEAD)
            .Int32(Link.Encode(5)).Int32(Link.Encode(6)).Int32(Link.Encode(7)).At(0x80).ToArray();
        Assert.Equal(new TrcmRecord(19, Link.Encode(5), Link.Encode(6), Link.Encode(7)), Trcm.Read(Instance("TRCM", payload)));
    }

    [Fact]
    public void Per_part_arrays_have_a_uint16_count_at_0x1E()
    {
        var links = new PayloadWriter().At(0x1E).UInt16(2).Int32(Link.Encode(8)).Int32(0).ToArray();
        Assert.Equal(new[] { Link.Encode(8), 0 }, Trga.Read(Instance("TRGA", links)));
        Assert.Equal(new[] { Link.Encode(8), 0 }, Trma.Read(Instance("TRMA", links)));

        var offsets = new PayloadWriter().At(0x1E).UInt16(2).Vector3(0, 0, 0).Vector3(3.916f, 0, 0).ToArray();
        Assert.Equal(new[] { Vector3.Zero, new Vector3(3.916f, 0, 0) }, Trta.Read(Instance("TRTA", offsets)));

        var tria = new PayloadWriter().At(0x1E).UInt16(2).Byte(0).Byte(1).Byte(0).Byte(0xDE)
            .Byte(0).Byte(0).Byte(0).Byte(0xDE).ToArray();
        Assert.Equal(new[] { new TriaEntry(0, 1, 0), new TriaEntry(0, 0, 0) }, Tria.Read(Instance("TRIA", tria)));
    }

    [Fact]
    public void Per_part_count_beyond_the_instance_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => Trta.Read(Instance("TRTA", new PayloadWriter().At(0x1E).UInt16(19).ToArray())));
        Assert.StartsWith("t.dat #0 TRTA @0x1E:", ex.Message);
    }
}
