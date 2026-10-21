using System.Buffers.Binary;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// Microsoft ADPCM decoding (R-SndDecode, docs/formats/sound.md §1.2): per block and channel a 7-byte header
/// (predictor index, delta, sample 1, sample 2, interleaved field by field), output sample 2 then sample 1, then one
/// signed nibble per sample, high nibble first, channels alternating. The predictor divides by 256 truncating toward
/// zero; the last block may be short.
/// </summary>
public static class MsAdpcm
{
    private static readonly int[] Adapt = { 230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230 };

    /// <summary>Header bytes per channel at the start of every block.</summary>
    public const int HeaderBytesPerChannel = 7;

    /// <summary>
    /// Frames decoded from <paramref name="dataSize"/> bytes: <paramref name="samplesPerBlock"/> per full block, and
    /// 2 + (remaining − 7·ch)·2/ch from a short last block (none if it cannot hold its headers).
    /// </summary>
    public static int FrameCount(int dataSize, int channels, int blockAlign, int samplesPerBlock)
    {
        int full = dataSize / blockAlign;
        int remaining = dataSize % blockAlign;
        int frames = full * samplesPerBlock;
        if (remaining >= HeaderBytesPerChannel * channels)
            frames += Math.Min(samplesPerBlock, 2 + (remaining - HeaderBytesPerChannel * channels) * 2 / channels);
        return frames;
    }

    /// <summary>Decodes to interleaved 16-bit samples (<see cref="FrameCount"/> × channels values).</summary>
    public static short[] Decode(ReadOnlySpan<byte> data, int channels, int blockAlign, int samplesPerBlock,
        ReadOnlySpan<short> coefficients)
    {
        if (channels is < 1 or > 2) throw new ArgumentOutOfRangeException(nameof(channels), channels, "1 or 2 channels");
        if (blockAlign < HeaderBytesPerChannel * channels || samplesPerBlock < 2)
            throw new ArgumentException($"block {blockAlign} bytes / {samplesPerBlock} samples is not a valid ADPCM layout");
        int pairs = coefficients.Length / 2;
        var output = new short[FrameCount(data.Length, channels, blockAlign, samplesPerBlock) * channels];
        int written = 0;
        Span<int> predictor1 = stackalloc int[2], predictor2 = stackalloc int[2], delta = stackalloc int[2];
        Span<int> sample1 = stackalloc int[2], sample2 = stackalloc int[2];
        for (int start = 0; start + HeaderBytesPerChannel * channels <= data.Length; start += blockAlign)
        {
            var block = data.Slice(start, Math.Min(blockAlign, data.Length - start));
            int at = 0;
            for (int c = 0; c < channels; c++)
            {
                int index = block[at++];
                if (index >= pairs) throw new ArgumentException($"predictor index {index} at byte {start} (only {pairs} pairs)");
                predictor1[c] = coefficients[index * 2];
                predictor2[c] = coefficients[index * 2 + 1];
            }
            for (int c = 0; c < channels; c++, at += 2) delta[c] = BinaryPrimitives.ReadInt16LittleEndian(block[at..]);
            for (int c = 0; c < channels; c++, at += 2) sample1[c] = BinaryPrimitives.ReadInt16LittleEndian(block[at..]);
            for (int c = 0; c < channels; c++, at += 2) sample2[c] = BinaryPrimitives.ReadInt16LittleEndian(block[at..]);
            for (int c = 0; c < channels; c++) output[written++] = (short)sample2[c];
            for (int c = 0; c < channels; c++) output[written++] = (short)sample1[c];

            int nibbles = Math.Min((block.Length - at) * 2, (samplesPerBlock - 2) * channels);
            for (int k = 0; k < nibbles; k++)
            {
                int c = k % channels;
                int b = block[at + k / 2];
                int nibble = (k & 1) == 0 ? b >> 4 : b & 0xF;
                int signed = nibble >= 8 ? nibble - 16 : nibble;
                // C# integer division truncates toward zero, as the reference decoder does (an arithmetic shift would not).
                int predicted = (sample1[c] * predictor1[c] + sample2[c] * predictor2[c]) / 256;
                int value = Math.Clamp(predicted + signed * delta[c], short.MinValue, short.MaxValue);
                sample2[c] = sample1[c];
                sample1[c] = value;
                delta[c] = Math.Max(16, Adapt[nibble] * delta[c] / 256);
                output[written++] = (short)value;
            }
        }
        return written == output.Length ? output : output[..written];
    }

    /// <summary>Little-endian 16-bit PCM bytes as interleaved samples.</summary>
    public static short[] DecodePcm16(ReadOnlySpan<byte> data)
    {
        var output = new short[data.Length / 2];
        for (int i = 0; i < output.Length; i++) output[i] = BinaryPrimitives.ReadInt16LittleEndian(data[(i * 2)..]);
        return output;
    }
}
