using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

/// <summary>
/// Godot streams of decoded samples (R-SndDecode: 16-bit PCM at the stored rate, never resampled), made on first use and
/// kept until the level is left (<see cref="Clear"/>). Main thread only.
/// </summary>
public static class AudioCache
{
    private static readonly Dictionary<SoundSample, AudioStreamWav> Streams = new(ReferenceEqualityComparer.Instance);

    /// <summary>The sample as a one-shot stream.</summary>
    public static AudioStreamWav Stream(SoundSample sample)
    {
        if (Streams.TryGetValue(sample, out var stream)) return stream;
        stream = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = sample.SampleRate, Stereo = sample.Channels == 2,
            Data = MemoryMarshal.AsBytes(sample.Pcm.AsSpan()).ToArray(),
        };
        return Streams[sample] = stream;
    }

    /// <summary>Forgets every stream (the level's samples go with its sound library).</summary>
    public static void Clear() => Streams.Clear();
}
