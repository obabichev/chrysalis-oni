using OniNextgen.Formats;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class OsbdTests
{
    [Theory]
    [InlineData(1, 188)]
    [InlineData(4, 188)]
    [InlineData(5, 192)]
    [InlineData(6, 196)]
    public void Ambient_bodies_of_every_version_are_consumed_exactly(int version, int bodySize)
    {
        var blob = SoundPayloads.Ambient(version, SoundPriority.Highest, AmbientFlags.InterruptTracksOnStop | AmbientFlags.PlayOnce,
            sphere: 10, minElapsed: 2, maxElapsed: 5, minDistance: 10, maxDistance: 50, base1: "c00_01_18shinatama",
            outSound: "out_snd", threshold: 2, minOcclusion: 0.25f);

        var a = Assert.IsType<AmbientSound>(Osbd.Read("OSBDc00_01_18shinatama.amb", blob));

        Assert.Equal(12 + bodySize, blob.Length);
        Assert.Equal(("c00_01_18shinatama", version, SoundPriority.Highest), (a.Name, a.Version, a.Priority));
        Assert.Equal(AmbientFlags.InterruptTracksOnStop | AmbientFlags.PlayOnce, a.Flags);
        Assert.Equal((10f, 2f, 5f, 10f, 50f), (a.SphereRadius, a.MinElapsed, a.MaxElapsed, a.MinDistance, a.MaxDistance));
        Assert.Equal((null, "c00_01_18shinatama", null, null, "out_snd"), (a.Detail, a.Base1, a.Base2, a.In, a.Out));
        Assert.Equal(version >= 5 ? 2 : 3, a.Threshold);
        Assert.Equal(version >= 6 ? 0.25f : 0, a.MinOcclusion);
    }

    [Theory]
    [InlineData(1, 8)]
    [InlineData(2, 12)]
    [InlineData(3, 16)]
    [InlineData(5, 16)]
    [InlineData(6, 20)]
    public void Group_bodies_of_every_version_are_consumed_exactly(int version, int headerSize)
    {
        var permutations = new[] { new SoundPermutation(10, 0.8f, 1, 0.9f, 1.1f, "a.aif"), SoundPayloads.Permutation("b.aif", 5) };
        var blob = SoundPayloads.Group(version, 2, volume: 2, pitch: 0.5f, flags: 1, permutations);

        var g = Assert.IsType<SoundGroup>(Osbd.Read("OSBDmus test.grp", blob));

        Assert.Equal(12 + headerSize + 52 * 2, blob.Length);
        Assert.Equal(("mus_test", 2), (g.Name, g.Channels));
        Assert.Equal(version >= 2 ? 2f : 1f, g.Volume);
        Assert.Equal(version >= 3 ? 0.5f : 1f, g.Pitch);
        Assert.Equal(version >= 6, g.PreventRepeat);
        Assert.Equal(permutations, g.Permutations);
    }

    [Theory]
    [InlineData(5, 3, false)]
    [InlineData(5, 4, true)]
    [InlineData(6, 4, false)]
    public void Before_version_6_a_group_with_four_permutations_prevents_repeats(int version, int count, bool expected)
    {
        var permutations = Enumerable.Range(1, count).Select(i => SoundPayloads.Permutation($"p{i}.aif")).ToArray();

        var g = (SoundGroup)Osbd.Read("g.grp", SoundPayloads.Group(version, 1, flags: 0, permutations: permutations));

        Assert.Equal(expected, g.PreventRepeat);
    }

    [Theory]
    [InlineData(3, 56)]
    [InlineData(4, 92)]
    [InlineData(5, 96)]
    [InlineData(6, 100)]
    public void Impulse_bodies_of_every_version_are_consumed_exactly(int version, int bodySize)
    {
        var blob = SoundPayloads.Impulse(version, "kon_land_con", SoundPriority.Normal, 10, 100, alternateThreshold: 2,
            alternate: "kon_land_alt", impactVelocity: 25, minOcclusion: 0.5f);

        var i = Assert.IsType<ImpulseSound>(Osbd.Read("OSBDkon_land_con.imp", blob));

        Assert.Equal(12 + bodySize, blob.Length);
        Assert.Equal(("kon_land_con", "kon_land_con", SoundPriority.Normal, 10f, 100f), (i.Name, i.Group, i.Priority, i.MinDistance, i.MaxDistance));
        Assert.Equal(version >= 4 ? (2, "kon_land_alt") : (0, null), (i.AlternateThreshold, i.AlternateImpulse));
        Assert.Equal(version >= 5 ? 25f : 0f, i.ImpactVelocity);
        Assert.Equal(version >= 6 ? 0.5f : 0f, i.MinOcclusion);
    }

    [Fact]
    public void Leftover_or_missing_bytes_and_unknown_classes_are_format_errors()
    {
        var blob = SoundPayloads.Impulse(3, "g", SoundPriority.Low);
        var longer = blob.Concat(new byte[4]).ToArray();
        BitConverter.GetBytes(longer.Length - 8).CopyTo(longer, 4);
        Assert.Contains("4 bytes left", Assert.Throws<OniFormatException>(() => Osbd.Read("x.imp", longer)).Message);

        var older = (byte[])blob.Clone();
        BitConverter.GetBytes(4).CopyTo(older, 8);   // version 4 needs the alternate impulse fields
        Assert.Contains("record body ends", Assert.Throws<OniFormatException>(() => Osbd.Read("x.imp", older)).Message);

        var badSize = (byte[])blob.Clone();
        BitConverter.GetBytes(1).CopyTo(badSize, 4);
        Assert.Contains("does not match", Assert.Throws<OniFormatException>(() => Osbd.Read("x.imp", badSize)).Message);

        var unknown = (byte[])blob.Clone();
        BitConverter.GetBytes(0x41424344u).CopyTo(unknown, 0);
        Assert.Contains("unknown sound class", Assert.Throws<OniFormatException>(() => Osbd.Read("x.imp", unknown)).Message);
    }

    [Fact]
    public void Record_names_drop_the_prefix_and_extension_and_turn_spaces_into_underscores()
    {
        Assert.Equal("c00_01_18shinatama", Osbd.RecordName("OSBDc00_01_18shinatama.amb"));
        Assert.Equal("door_open_a", Osbd.RecordName("OSBDdoor open a.grp"));
        Assert.Equal("plain", Osbd.RecordName("plain"));
    }
}
