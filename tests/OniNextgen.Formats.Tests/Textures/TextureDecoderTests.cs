using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Textures;

public class TextureDecoderTests
{
    private static byte[] Px16(int value) => BitConverter.GetBytes((ushort)value);

    [Fact]
    public void Bgr555_expands_with_bit_replication_and_is_opaque() =>
        Assert.Equal(new byte[] { 255, 0, 132, 255 },
            TextureDecoder.Decode(TexturePixelFormat.Bgr555, Px16(0x7C10), 1, 1));

    [Theory]
    [InlineData(0xFC00, 255)]
    [InlineData(0x7C00, 0)]
    public void Bgra5551_uses_the_top_bit_as_alpha(int value, int alpha) =>
        Assert.Equal(new byte[] { 255, 0, 0, (byte)alpha },
            TextureDecoder.Decode(TexturePixelFormat.Bgra5551, Px16(value), 1, 1));

    [Fact]
    public void Bgra4444_expands_each_nibble() =>
        Assert.Equal(new byte[] { 136, 68, 204, 255 },
            TextureDecoder.Decode(TexturePixelFormat.Bgra4444, Px16(0xF84C), 1, 1));

    [Fact]
    public void Bgrx8888_swaps_to_rgba_and_ignores_the_fourth_byte() =>
        // First pixel of TXMPafternoon_back (vanilla level1); OniSplit exports (237, 205, 199, 255).
        Assert.Equal(new byte[] { 237, 205, 199, 255 },
            TextureDecoder.Decode(TexturePixelFormat.Bgrx8888, new byte[] { 0xC7, 0xCD, 0xED, 0x00 }, 1, 1));

    [Fact]
    public void Dxt1_four_color_block()
    {
        // c0 = red (0xF800) > c1 = blue (0x001F); pixels 0..3 use palette entries 0..3, the rest entry 0.
        var block = new byte[] { 0x00, 0xF8, 0x1F, 0x00, 0xE4, 0x00, 0x00, 0x00 };
        var rgba = TextureDecoder.Decode(TexturePixelFormat.Dxt1, block, 4, 4);

        Assert.Equal(new byte[] { 255, 0, 0, 255 }, rgba[0..4]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, rgba[4..8]);
        Assert.Equal(new byte[] { 170, 0, 85, 255 }, rgba[8..12]);
        Assert.Equal(new byte[] { 85, 0, 170, 255 }, rgba[12..16]);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, rgba[60..64]);
    }

    [Fact]
    public void Dxt1_three_color_block_has_transparent_black()
    {
        // c0 = blue (0x001F) <= c1 = red (0xF800): entry 2 = average, entry 3 = transparent black.
        var block = new byte[] { 0x1F, 0x00, 0x00, 0xF8, 0b11_10_00_00, 0x00, 0x00, 0x00 };
        var rgba = TextureDecoder.Decode(TexturePixelFormat.Dxt1, block, 4, 4);

        Assert.Equal(new byte[] { 127, 0, 127, 255 }, rgba[8..12]);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, rgba[12..16]);
        Assert.True(TextureDecoder.HasTransparency(rgba));
    }

    [Fact]
    public void Dxt1_smaller_than_a_block_is_cropped()
    {
        var block = new byte[] { 0x00, 0xF8, 0x1F, 0x00, 0xE4, 0x00, 0x00, 0x00 };
        var rgba = TextureDecoder.Decode(TexturePixelFormat.Dxt1, block, 2, 2);

        Assert.Equal(16, rgba.Length);
        Assert.Equal(new byte[] { 255, 0, 0, 255, 0, 0, 255, 255, 255, 0, 0, 255, 255, 0, 0, 255 }, rgba);
    }

    [Theory]
    [InlineData(TexturePixelFormat.Bgr555, 4, 2, 16)]
    [InlineData(TexturePixelFormat.Bgra4444, 1, 1, 2)]
    [InlineData(TexturePixelFormat.Bgrx8888, 2, 2, 16)]
    [InlineData(TexturePixelFormat.Dxt1, 8, 8, 32)]
    [InlineData(TexturePixelFormat.Dxt1, 2, 2, 8)]
    [InlineData(TexturePixelFormat.Dxt1, 6, 6, 32)]
    public void DataSize_matches_format(TexturePixelFormat format, int width, int height, int expected) =>
        Assert.Equal(expected, TextureDecoder.DataSize(format, width, height));

    [Fact]
    public void Decode_rejects_short_input() =>
        Assert.Throws<ArgumentException>(() => TextureDecoder.Decode(TexturePixelFormat.Bgr555, new byte[3], 2, 1));

    [Fact]
    public void Unknown_format_is_not_supported() =>
        Assert.Throws<NotSupportedException>(() => TextureDecoder.Decode((TexturePixelFormat)3, new byte[16], 2, 2));

    [Fact]
    public void HasTransparency_is_false_for_opaque_pixels() =>
        Assert.False(TextureDecoder.HasTransparency(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }));
}
