using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic OSBD blobs and SNDD instances (docs/formats/sound.md §1.1, §2).</summary>
public static class SoundPayloads
{
    /// <summary>The standard MS-ADPCM coefficient pairs, flattened.</summary>
    public static readonly short[] StandardCoefficients = { 256, 0, 512, -256, 0, 0, 192, 64, 240, 0, 460, -208, 392, -232 };

    public static byte[] Ambient(int version, SoundPriority priority, AmbientFlags flags, float sphere = 10,
        float minElapsed = 0, float maxElapsed = 0, float minDistance = 10, float maxDistance = 50, string detail = "",
        string base1 = "", string base2 = "", string inSound = "", string outSound = "", int threshold = 3,
        float minOcclusion = 0)
    {
        var w = new BinaryWriter(new MemoryStream());
        w.Write((uint)priority);
        w.Write((uint)flags);
        w.Write(sphere);
        w.Write(minElapsed);
        w.Write(maxElapsed);
        w.Write(minDistance);
        w.Write(maxDistance);
        foreach (var name in new[] { detail, base1, base2, inSound, outSound }) Name(w, name);
        if (version >= 5) w.Write(threshold);
        if (version >= 6) w.Write(minOcclusion);
        return Blob(Osbd.Ambient, version, w);
    }

    public static byte[] Group(int version, int channels, float volume = 1, float pitch = 1, ushort flags = 0,
        params SoundPermutation[] permutations)
    {
        var w = new BinaryWriter(new MemoryStream());
        if (version >= 2) w.Write(volume);
        if (version >= 3) w.Write(pitch);
        if (version >= 6)
        {
            w.Write(flags);
            w.Write((ushort)0xBEEF);   // run-time data
        }
        w.Write(channels);
        w.Write(permutations.Length);
        foreach (var p in permutations)
        {
            w.Write(p.Weight);
            w.Write(p.MinVolume);
            w.Write(p.MaxVolume);
            w.Write(p.MinPitch);
            w.Write(p.MaxPitch);
            Name(w, p.Sample);
        }
        return Blob(Osbd.Group, version, w);
    }

    public static byte[] Impulse(int version, string group, SoundPriority priority, float minDistance = 10,
        float maxDistance = 100, int alternateThreshold = 0, string alternate = "", float impactVelocity = 0,
        float minOcclusion = 0)
    {
        var w = new BinaryWriter(new MemoryStream());
        Name(w, group);
        w.Write((uint)priority);
        w.Write(minDistance);
        w.Write(maxDistance);
        w.Write(360f);
        w.Write(360f);
        w.Write(0f);
        if (version >= 4)
        {
            w.Write(alternateThreshold);
            Name(w, alternate);
        }
        if (version >= 5) w.Write(impactVelocity);
        if (version >= 6) w.Write(minOcclusion);
        return Blob(Osbd.Impulse, version, w);
    }

    /// <summary>A permutation with weight 10 and unit volume and pitch.</summary>
    public static SoundPermutation Permutation(string sample, int weight = 10) => new(weight, 1, 1, 1, 1, sample);

    /// <summary>An OSBD instance payload pointing at <paramref name="blob"/> in <paramref name="raw"/>.</summary>
    public static byte[] OsbdInstance(RawBlob raw, byte[] blob) =>
        new PayloadWriter().At(0x08).Int32(blob.Length).UInt32(raw.Add(blob)).At(0x20).ToArray();

    /// <summary>An SNDD instance payload (0x48 bytes used) for MS-ADPCM or PCM data stored in <paramref name="raw"/>.</summary>
    public static byte[] SnddInstance(RawBlob raw, byte[] data, SoundFormat format, int channels, int rate, int blockAlign,
        int samplesPerBlock, int durationTicks)
    {
        var w = new PayloadWriter().At(0x08).Int32(8).UInt16((ushort)format).UInt16((ushort)channels).Int32(rate)
            .Int32(rate * blockAlign / Math.Max(1, samplesPerBlock)).UInt16((ushort)blockAlign)
            .UInt16((ushort)(format == SoundFormat.MsAdpcm ? 4 : 16)).UInt16((ushort)(format == SoundFormat.MsAdpcm ? 32 : 0))
            .UInt16((ushort)samplesPerBlock).UInt16((ushort)(format == SoundFormat.MsAdpcm ? 7 : 0));
        foreach (var c in StandardCoefficients) w.Int16(format == SoundFormat.MsAdpcm ? c : (short)0);
        return w.UInt16((ushort)durationTicks).Int32(data.Length).UInt32(data.Length == 0 ? 0 : raw.Add(data)).At(0x60).ToArray();
    }

    private static void Name(BinaryWriter w, string name)
    {
        var bytes = new byte[32];
        Encoding.Latin1.GetBytes(name).CopyTo(bytes, 0);
        w.Write(bytes);
    }

    private static byte[] Blob(OniNextgen.Formats.Container.Tag tag, int version, BinaryWriter body)
    {
        var bytes = ((MemoryStream)body.BaseStream).ToArray();
        var w = new BinaryWriter(new MemoryStream());
        w.Write(tag.Value);
        w.Write(bytes.Length + 4);
        w.Write(version);
        w.Write(bytes);
        return ((MemoryStream)w.BaseStream).ToArray();
    }
}
