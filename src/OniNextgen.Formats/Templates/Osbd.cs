using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Sound priorities (sound.md §2.1): dialogue, music and script ambients play at Highest.</summary>
public enum SoundPriority
{
    Low, Normal, High, Highest,
}

/// <summary>Ambient flags (sound.md §2.1).</summary>
[Flags]
public enum AmbientFlags : uint
{
    None = 0,
    InterruptTracksOnStop = 0x1, PlayOnce = 0x2, CanPan = 0x4,
}

/// <summary>
/// One OSBD sound record. <see cref="Name"/> is the instance name without the OSBD prefix and extension, spaces turned
/// into underscores (case kept; lookups ignore case).
/// </summary>
public abstract record SoundRecord(string Name, int Version);

/// <summary>
/// An ambient sound (OSAm, sound.md §2.1): distances are the full-volume and silent radii in sound units (feet); the
/// five tracks are group names (null = none); elapsed times are seconds between detail sounds.
/// </summary>
public sealed record AmbientSound(string Name, int Version, SoundPriority Priority, AmbientFlags Flags, float SphereRadius,
    float MinElapsed, float MaxElapsed, float MinDistance, float MaxDistance, string? Detail, string? Base1, string? Base2,
    string? In, string? Out, int Threshold, float MinOcclusion) : SoundRecord(Name, Version);

/// <summary>One weighted permutation of a group: volume and pitch ranges and the sample name (extension included).</summary>
public sealed record SoundPermutation(int Weight, float MinVolume, float MaxVolume, float MinPitch, float MaxPitch, string Sample);

/// <summary>A sound group (OSGr, sound.md §2.2); before version 6 PreventRepeat is on when it has ≥ 4 permutations.</summary>
public sealed record SoundGroup(string Name, int Version, float Volume, float Pitch, bool PreventRepeat, int Channels,
    IReadOnlyList<SoundPermutation> Permutations) : SoundRecord(Name, Version);

/// <summary>An impulse sound (OSIm, sound.md §2.3); the angle fields are not used at play time and not kept.</summary>
public sealed record ImpulseSound(string Name, int Version, string Group, SoundPriority Priority, float MinDistance,
    float MaxDistance, int AlternateThreshold, string? AlternateImpulse, float ImpactVelocity, float MinOcclusion)
    : SoundRecord(Name, Version);

/// <summary>
/// OSBD sound records (sound.md §2): the instance holds the blob's size (0x08) and .raw offset (0x0C); the blob starts
/// with the class tag (<c>OSAm</c>, <c>OSGr</c>, <c>OSIm</c>), the size of the rest, the version, then the body, which
/// must be consumed exactly.
/// </summary>
public static class Osbd
{
    public static readonly Tag Id = Tag.Parse("OSBD");
    public static readonly Tag Ambient = Tag.Parse("OSAm"), Group = Tag.Parse("OSGr"), Impulse = Tag.Parse("OSIm");

    /// <summary>The record name for an instance name: without the OSBD prefix and the extension, spaces → underscores.</summary>
    public static string RecordName(string instanceName)
    {
        string name = instanceName.StartsWith("OSBD", StringComparison.Ordinal) ? instanceName[4..] : instanceName;
        int dot = name.LastIndexOf('.');
        return (dot >= 0 ? name[..dot] : name).Replace(' ', '_');
    }

    /// <summary>Parses one blob; <paramref name="instanceName"/> gives the record name (see <see cref="RecordName"/>).</summary>
    public static SoundRecord Read(string instanceName, ReadOnlySpan<byte> blob)
    {
        string name = RecordName(instanceName);
        if (blob.Length < 12) throw Error(instanceName, $"blob of {blob.Length} bytes");
        var tag = new Tag(BinaryPrimitives.ReadUInt32LittleEndian(blob));
        int size = BinaryPrimitives.ReadInt32LittleEndian(blob[4..]);
        if (size != blob.Length - 8) throw Error(instanceName, $"size field {size} does not match the blob ({blob.Length} bytes)");
        int version = BinaryPrimitives.ReadInt32LittleEndian(blob[8..]);
        var body = new Body(blob[12..], instanceName);
        SoundRecord record;
        if (tag == Ambient)
        {
            var priority = (SoundPriority)body.U32();
            var flags = (AmbientFlags)body.U32();
            float sphere = body.F32(), minElapsed = body.F32(), maxElapsed = body.F32(), minDistance = body.F32(), maxDistance = body.F32();
            string? detail = body.Name(), base1 = body.Name(), base2 = body.Name(), inSound = body.Name(), outSound = body.Name();
            int threshold = version >= 5 ? (int)body.U32() : 3;
            float minOcclusion = version >= 6 ? body.F32() : 0;
            record = new AmbientSound(name, version, priority, flags, sphere, minElapsed, maxElapsed, minDistance, maxDistance,
                detail, base1, base2, inSound, outSound, threshold, minOcclusion);
        }
        else if (tag == Group)
        {
            float volume = version >= 2 ? body.F32() : 1;
            float pitch = version >= 3 ? body.F32() : 1;
            int flags = 0;
            if (version >= 6)
            {
                flags = body.U16();
                body.U16();   // run-time data
            }
            int channels = (int)body.U32();
            int count = (int)body.U32();
            if (count < 0 || count > body.Left / 52) throw Error(instanceName, $"{count} permutations do not fit");
            var permutations = new SoundPermutation[count];
            for (int i = 0; i < count; i++)
                permutations[i] = new SoundPermutation((int)body.U32(), body.F32(), body.F32(), body.F32(), body.F32(), body.Name() ?? "");
            bool preventRepeat = version >= 6 ? (flags & 1) != 0 : count >= 4;
            record = new SoundGroup(name, version, volume, pitch, preventRepeat, channels, permutations);
        }
        else if (tag == Impulse)
        {
            string group = body.Name() ?? "";
            var priority = (SoundPriority)body.U32();
            float minDistance = body.F32(), maxDistance = body.F32();
            body.F32();   // angle: full volume
            body.F32();   // angle: minimum
            body.F32();   // angle: minimum attenuation
            int alternateThreshold = 0;
            string? alternate = null;
            if (version >= 4)
            {
                alternateThreshold = (int)body.U32();
                alternate = body.Name();
            }
            float impactVelocity = version >= 5 ? body.F32() : 0;
            float minOcclusion = version >= 6 ? body.F32() : 0;
            record = new ImpulseSound(name, version, group, priority, minDistance, maxDistance, alternateThreshold, alternate,
                impactVelocity, minOcclusion);
        }
        else throw Error(instanceName, $"unknown sound class {tag}");
        if (body.Left != 0) throw Error(instanceName, $"{body.Left} bytes left after a version {version} {tag}");
        return record;
    }

    /// <summary>
    /// Every OSBD record of a file in instance order. A record that fails to read throws, or, when
    /// <paramref name="warnings"/> is given, is reported there and skipped.
    /// </summary>
    public static IReadOnlyList<SoundRecord> ReadAll(InstanceFile file, ICollection<string>? warnings = null)
    {
        var result = new List<SoundRecord>();
        foreach (var d in file.Instances)
        {
            if (d.Tag != Id || d.IsPlaceholder) continue;
            var instance = new InstanceRef(file, d.Index);
            try
            {
                var r = new InstanceReader(instance, Id);
                int size = r.ReadInt32(0x08);
                uint offset = r.ReadUInt32(0x0C);
                var raw = file.Raw ?? throw new OniFormatException(file.FileName, "sound records need the .raw, which is missing");
                result.Add(Read(d.Name ?? $"#{d.Index}", raw.Read(offset, size)));
            }
            catch (OniFormatException ex) when (warnings is not null)
            {
                warnings.Add(ex.Message);
            }
        }
        return result;
    }

    private static OniFormatException Error(string instanceName, string message) => new(instanceName, $"OSBD: {message}");

    /// <summary>Sequential little-endian reads over a record body with bounds checks.</summary>
    private ref struct Body
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly string _context;
        private int _at;

        public Body(ReadOnlySpan<byte> data, string context)
        {
            _data = data;
            _context = context;
            _at = 0;
        }

        public int Left => _data.Length - _at;

        public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public float F32() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

        /// <summary>A char[32] name; null when empty.</summary>
        public string? Name()
        {
            var bytes = Take(32);
            int end = bytes.IndexOf((byte)0);
            var text = Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
            return text.Length == 0 ? null : text;
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (_at + count > _data.Length) throw Error(_context, $"record body ends at {_data.Length} bytes, needed {_at + count}");
            var span = _data.Slice(_at, count);
            _at += count;
            return span;
        }
    }
}
