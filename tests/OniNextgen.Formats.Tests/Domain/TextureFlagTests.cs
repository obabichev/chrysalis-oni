using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Domain;

public class TextureFlagTests
{
    /// <summary>A 1x1 TXMP; format 0 (BGRA4444) with pixel 0x0F00 is red with alpha 0, format 1 (BGR555) 0x7C00 is opaque red.</summary>
    private static Texture Load(uint flags, uint format = 1, ushort pixel = 0x7C00, int environmentMap = 0)
    {
        var b = new DatFileBuilder();
        b.Add("TXMP", "TXMPt", new PayloadWriter().At(0x88).UInt32(flags).UInt16(1).UInt16(1).UInt32(format)
            .Int32(0).Int32(environmentMap).UInt32(0).UInt32(0).At(0xC0).ToArray());
        var raw = RawFile.FromBytes("t.raw", BitConverter.GetBytes(pixel));
        return TextureLoader.Load(new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), raw), 0));
    }

    [Theory]
    [InlineData(0x1001u, true, true)]
    [InlineData(0x1005u, false, true)]
    [InlineData(0x1009u, true, false)]
    [InlineData(0x100Du, false, false)]
    public void Wrap_flags_reach_the_domain_texture(uint flags, bool repeatU, bool repeatV)
    {
        var texture = Load(flags);
        Assert.Equal((TextureFlags)flags, texture.Flags);
        Assert.Equal(repeatU, texture.RepeatU);
        Assert.Equal(repeatV, texture.RepeatV);
    }

    [Fact]
    public void Alpha_is_transparency_unless_the_texture_has_an_environment_map()
    {
        var plain = Load(0x1001, format: 0, pixel: 0x0F00);
        Assert.True(plain.HasAlpha);
        Assert.False(plain.HasEnvironmentMap);
        Assert.True(plain.AlphaIsOpacity);

        var shiny = Load(0x1211, format: 0, pixel: 0x0F00, environmentMap: Link.Encode(0));
        Assert.True(shiny.HasAlpha);
        Assert.True(shiny.HasEnvironmentMap);
        Assert.False(shiny.AlphaIsOpacity);

        Assert.False(Load(0x1001).AlphaIsOpacity);   // opaque pixels: nothing to cut out
    }
}
