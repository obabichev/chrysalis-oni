using System.Buffers.Binary;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class MsAdpcmTests
{
    private static readonly short[] Coefficients = SoundPayloads.StandardCoefficients;

    /// <summary>A block header for each channel (predictor indices, deltas, sample 1, sample 2), then the nibble bytes.</summary>
    private static byte[] Block(byte[] predictors, short[] deltas, short[] sample1, short[] sample2, params byte[] nibbles)
    {
        var bytes = new List<byte>(predictors);
        foreach (var values in new[] { deltas, sample1, sample2 })
            foreach (var v in values)
            {
                var b = new byte[2];
                BinaryPrimitives.WriteInt16LittleEndian(b, v);
                bytes.AddRange(b);
            }
        bytes.AddRange(nibbles);
        return bytes.ToArray();
    }

    [Fact]
    public void A_mono_block_outputs_sample_2_then_sample_1_then_its_nibbles_high_first()
    {
        // Predictor 5 (460, −208), delta 16: the first prediction is −117200 / 256 = −457.8, truncated to −457 (a shift
        // would give −458), plus 7 × 16 = −345; nibbles 7, F (−1), 0, 8 (−8), 0, 0.
        var block = Block(new byte[] { 5 }, new short[] { 16 }, new short[] { -300 }, new short[] { -100 }, 0x7F, 0x08, 0x00);

        var pcm = MsAdpcm.Decode(block, 1, 10, 8, Coefficients);

        Assert.Equal(new short[] { -100, -300, -345, -414, -463, -735, -944, -1099 }, pcm);
    }

    [Fact]
    public void A_short_last_block_decodes_two_plus_its_nibbles()
    {
        var full = Block(new byte[] { 5 }, new short[] { 16 }, new short[] { -300 }, new short[] { -100 }, 0x7F, 0x08, 0x00);
        var shortBlock = Block(new byte[] { 1 }, new short[] { 20 }, new short[] { 1000 }, new short[] { 900 }, 0x9A);

        var pcm = MsAdpcm.Decode(full.Concat(shortBlock).ToArray(), 1, 10, 8, Coefficients);

        Assert.Equal(12, pcm.Length);
        Assert.Equal(new short[] { 900, 1000, 960, 638 }, pcm[8..]);
        Assert.Equal(12, MsAdpcm.FrameCount(18, 1, 10, 8));
        Assert.Equal(8, MsAdpcm.FrameCount(16, 1, 10, 8));   // 6 bytes left cannot hold a header
    }

    [Fact]
    public void A_stereo_block_interleaves_headers_and_nibbles_and_floors_the_delta_at_16()
    {
        // Channel 0: predictor 0, delta 16; nibble 1 adapts 230 × 16 / 256 = 14, floored to 16, so the next nibble E (−2)
        // moves by −32 (−28 without the floor). Channel 1: predictor 6, delta 32.
        var block = Block(new byte[] { 0, 6 }, new short[] { 16, 32 }, new short[] { 10, -10 }, new short[] { 5, -5 }, 0x12, 0xEF, 0x70);

        var pcm = MsAdpcm.Decode(block, 2, 17, 5, Coefficients);

        Assert.Equal(new short[] { 5, -5, 10, -10, 26, 54, -6, 63, 106, 47 }, pcm);
        Assert.Equal(5, MsAdpcm.FrameCount(17, 2, 17, 5));
        Assert.Equal(5 + 2 + 1, MsAdpcm.FrameCount(17 + 15, 2, 17, 5));   // 15 bytes: 14 header + 1 → 2 + 1 frames
    }

    [Fact]
    public void Samples_clamp_to_16_bits()
    {
        var block = Block(new byte[] { 0 }, new short[] { 4000 }, new short[] { 32000 }, new short[] { 0 }, 0x77);

        var pcm = MsAdpcm.Decode(block, 1, 8, 4, Coefficients);

        Assert.Equal(new short[] { 0, 32000, 32767, 32767 }, pcm);
    }

    [Fact]
    public void A_bad_predictor_index_is_rejected()
    {
        var block = Block(new byte[] { 7 }, new short[] { 16 }, new short[] { 0 }, new short[] { 0 }, 0x00);

        Assert.Contains("predictor index 7", Assert.Throws<ArgumentException>(() => MsAdpcm.Decode(block, 1, 8, 4, Coefficients)).Message);
    }

    [Fact]
    public void Pcm16_reads_little_endian_samples()
    {
        Assert.Equal(new short[] { 1, -2 }, MsAdpcm.DecodePcm16(new byte[] { 1, 0, 0xFE, 0xFF }));
    }
}
