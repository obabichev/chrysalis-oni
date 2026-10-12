using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class MeshTemplateTests
{
    private static InstanceRef Instance(string tag, byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add(tag, null, payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Vcra_reads_vectors()
    {
        var r = Instance("VCRA", new PayloadWriter().At(0x1C).Int32(2).Vector3(0, 1, 0).Vector3(0.6f, 0, -0.8f).ToArray());
        Assert.Equal(new[] { new Vector3(0, 1, 0), new Vector3(0.6f, 0, -0.8f) }, Vcra.Read(r));
    }

    [Fact]
    public void Idxa_keeps_the_strip_start_bit()
    {
        var r = Instance("IDXA", new PayloadWriter().At(0x1C).Int32(3).UInt32(0x80000005).UInt32(6).UInt32(7).ToArray());
        Assert.Equal(new uint[] { 0x80000005, 6, 7 }, Idxa.Read(r));
    }

    [Fact]
    public void M3gm_reads_its_links()
    {
        var payload = new PayloadWriter().At(0x08).UInt32(0)
            .Int32(Link.Encode(1)).Int32(Link.Encode(2)).Int32(Link.Encode(3)).Int32(Link.Encode(4))
            .Int32(Link.Encode(5)).Int32(Link.Encode(6)).Int32(0).Int32(0).At(0x40).ToArray();
        Assert.Equal(new M3gmRecord(Link.Encode(1), Link.Encode(2), Link.Encode(3), Link.Encode(4), Link.Encode(5),
            Link.Encode(6), 0), M3gm.Read(Instance("M3GM", payload)));
    }
}
