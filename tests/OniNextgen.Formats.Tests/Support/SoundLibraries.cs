using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic sound libraries for the sound-state tests: records as the OSBD reader makes them, samples by name and stored duration (no audio data).</summary>
public static class SoundLibraries
{
    /// <summary>A dialogue line: ambient (interrupt on stop, play once, Highest) → its group → sample <c>&lt;name&gt;.aif</c>.</summary>
    public static IEnumerable<SoundRecord> Line(string name) => new SoundRecord[]
    {
        new AmbientSound(name, 6, SoundPriority.Highest, AmbientFlags.InterruptTracksOnStop | AmbientFlags.PlayOnce, 10, 0, 0, 10, 50,
            null, name, null, null, null, 3, 0),
        Group(name, name + ".aif"),
    };

    /// <summary>A music ambient with optional in and out groups, its body group <paramref name="name"/>.</summary>
    public static AmbientSound Music(string name, string? inSound = null, string? outSound = null, AmbientFlags flags = AmbientFlags.None,
        string? base2 = null, string? detail = null, float minElapsed = 0, float maxElapsed = 0) =>
        new(name, 6, SoundPriority.Normal, flags, 10, minElapsed, maxElapsed, 10, 50, detail, name, base2, inSound, outSound, 3, 0);

    /// <summary>A group of weight-10, unit-volume permutations of the samples.</summary>
    public static SoundGroup Group(string name, params string[] samples) => Group(name, false, samples);

    public static SoundGroup Group(string name, bool preventRepeat, params string[] samples) =>
        new(name, 6, 1, 1, preventRepeat, 1, samples.Select(s => new SoundPermutation(10, 1, 1, 1, 1, s)).ToList());

    /// <summary>An impulse playing the group of its name (distances 10/100 feet).</summary>
    public static ImpulseSound Impulse(string name, float minDistance = 10, float maxDistance = 100) =>
        new(name, 6, name, SoundPriority.Normal, minDistance, maxDistance, 0, null, 0, 0);

    /// <summary>A library of the records and the samples (name, stored duration in ticks); the samples have no audio.</summary>
    public static SoundLibrary Of(IEnumerable<SoundRecord> records, params (string Sample, int Ticks)[] samples) =>
        new(records, samples.Select(s => (default(InstanceRef),
                new SnddRecord(s.Sample, SoundFormat.MsAdpcm, 1, 22050, 512, 1012, Array.Empty<short>(), s.Ticks, 0, 0))),
            Array.Empty<string>(), null);
}
