using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Templates;

public class TxmpTests
{
    [Fact]
    public void Reads_header_fields_like_TXMP330BINSIDE01()
    {
        var payload = new PayloadWriter().At(0x88)
            .UInt32(0x1001).UInt16(128).UInt16(64).UInt32(1)
            .Int32(Link.Encode(3)).Int32(0).UInt32(0x6CC040).UInt32(0)
            .At(0xC0).ToArray();
        var b = new DatFileBuilder();
        b.Add("TXMP", "TXMP330BINSIDE01", payload);

        var txmp = Txmp.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));

        Assert.Equal(new TxmpRecord((TextureFlags)0x1001, 128, 64, TexturePixelFormat.Bgr555,
            Link.Encode(3), 0, 0x6CC040), txmp);
        Assert.True(txmp.Flags.HasFlag(TextureFlags.HasMipMaps));
    }
}
