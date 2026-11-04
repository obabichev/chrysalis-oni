using System.Buffers.Binary;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class OnccShadowTests
{
    [Fact]
    public void Reads_the_shadow_block_at_its_offsets()
    {
        var d = new byte[Oncc.MinSize - 8];
        void F32(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at - 8), v);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x28 - 8), 0x1234);
        F32(0x2C, 12);
        F32(0x30, 8);
        F32(0x34, 6);
        F32(0x38, 4.5f);
        F32(0x3C, 3);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(0x40 - 8), 48);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(0x42 - 8), 40);
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCguard", d);

        var shadow = Oncc.ReadShadow(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));

        Assert.Equal(new OnccShadow(0x1234, 12, 8, 6, 4.5f, 3, 48, 40), shadow);
    }
}
