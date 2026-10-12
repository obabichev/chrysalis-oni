using System.Buffers.Binary;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Container;

public class TagTests
{
    [Fact]
    public void Parse_and_ToString_round_trip() =>
        Assert.Equal("TXMP", Tag.Parse("TXMP").ToString());

    [Fact]
    public void Value_matches_little_endian_read_of_reversed_bytes_on_disk()
    {
        // .dat files store the tag "AKEV" as the bytes 'V','E','K','A'.
        var tag = new Tag(BinaryPrimitives.ReadUInt32LittleEndian("VEKA"u8));
        Assert.Equal(Tag.Parse("AKEV"), tag);
    }

    [Theory]
    [InlineData("TXM")]
    [InlineData("TXMPX")]
    public void Parse_rejects_wrong_length(string text) =>
        Assert.Throws<ArgumentException>(() => Tag.Parse(text));

    [Fact]
    public void OniFormatException_message_carries_full_context()
    {
        var ex = new OniFormatException("level3_Final.dat", "unknown pixel format 15", 1234, Tag.Parse("TXMP"), 0x5A10);
        Assert.Equal("level3_Final.dat #1234 TXMP @0x5A10: unknown pixel format 15", ex.Message);
    }

    [Fact]
    public void OniFormatException_message_omits_unknown_parts() =>
        Assert.Equal("level0_Final.dat: bad header", new OniFormatException("level0_Final.dat", "bad header").Message);
}
