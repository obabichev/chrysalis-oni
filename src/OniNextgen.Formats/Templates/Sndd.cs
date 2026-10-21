using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Sample encodings in SNDD (docs/formats/sound.md §1.1): MS-ADPCM everywhere but one AE PCM sample.</summary>
public enum SoundFormat : ushort
{
    Pcm = 1,
    MsAdpcm = 2,
}

/// <summary>
/// A sample header (SNDD, sound.md §1.1). <see cref="Name"/> is the instance name without the SNDD prefix, extension
/// included (<c>c00_01_18shinatama.aif</c>); <see cref="Coefficients"/> holds the MS-ADPCM predictor pairs (c1, c2)
/// flattened (empty for PCM); <see cref="DurationTicks"/> is the stored length in 60 Hz ticks; the data is
/// <see cref="DataSize"/> bytes at <see cref="DataOffset"/> in the file's .raw.
/// </summary>
public sealed record SnddRecord(string Name, SoundFormat Format, int Channels, int SampleRate, int BlockAlign,
    int SamplesPerBlock, short[] Coefficients, int DurationTicks, int DataSize, int DataOffset);

public static class Sndd
{
    public static readonly Tag Id = Tag.Parse("SNDD");

    public static SnddRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        var format = (SoundFormat)r.ReadUInt16(0x0C);
        int channels = r.ReadUInt16(0x0E);
        if (format is not (SoundFormat.Pcm or SoundFormat.MsAdpcm)) throw r.Error(0x0C, $"unknown sample format {(int)format}");
        if (channels is < 1 or > 2) throw r.Error(0x0E, $"{channels} channels");
        int blockAlign = r.ReadUInt16(0x18);
        if (blockAlign == 0) throw r.Error(0x18, "block alignment 0");
        var coefficients = Array.Empty<short>();
        if (format == SoundFormat.MsAdpcm)
        {
            int count = r.ReadUInt16(0x20);
            if (count is < 1 or > 7) throw r.Error(0x20, $"{count} ADPCM coefficient pairs");
            coefficients = new short[count * 2];
            for (int i = 0; i < coefficients.Length; i++) coefficients[i] = (short)r.ReadUInt16(0x22 + i * 2);
        }
        string name = instance.Descriptor.Name ?? $"#{instance.Index}";
        return new SnddRecord(name.StartsWith("SNDD", StringComparison.Ordinal) ? name[4..] : name, format, channels,
            (int)r.ReadUInt32(0x10), blockAlign, r.ReadUInt16(0x1E), coefficients, r.ReadUInt16(0x3E), r.ReadInt32(0x40),
            r.ReadInt32(0x44));
    }

    /// <summary>The sample's encoded bytes from the file's .raw.</summary>
    public static byte[] ReadData(InstanceRef instance, SnddRecord record)
    {
        var file = instance.File;
        var raw = file.Raw ?? throw new OniFormatException(file.FileName,
            $"sample data needs {Path.ChangeExtension(file.FileName, ".raw")}, which is missing", instance.Index, instance.Tag);
        return raw.Read(record.DataOffset, record.DataSize);
    }
}
