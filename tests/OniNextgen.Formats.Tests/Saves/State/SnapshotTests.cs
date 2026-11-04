using OniNextgen.Formats.Container;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Spec §4.4: the container keeps its sections, refuses damage and tells an old format from a broken file.</summary>
public class SnapshotTests
{
    private static Snapshot Sample() => new()
    {
        GameVersion = "v0.1.0 (test)", Level = 8, Edition = DataEdition.AnniversaryEdition, Tick = 1234,
        Sections = new[] { ("ROWS", new byte[] { 1, 2, 3 }), ("HOST", Array.Empty<byte>()) },
    };

    [Fact]
    public void A_file_reads_back_as_it_was()
    {
        byte[] file = Sample().ToBytes();
        var back = Snapshot.Parse(file);
        Assert.Equal(("v0.1.0 (test)", 8, DataEdition.AnniversaryEdition, 1234), (back.GameVersion, back.Level, back.Edition, back.Tick));
        Assert.Equal(new byte[] { 1, 2, 3 }, back.Section("ROWS"));
        Assert.Equal(file, back.ToBytes());
    }

    [Fact]
    public void Damage_is_refused()
    {
        byte[] good = Sample().ToBytes();
        for (int at = 0; at < good.Length; at++)
        {
            if (at is >= 8 and < 12) continue;   // the version field has its own answer, below
            var flipped = (byte[])good.Clone();
            flipped[at] ^= 0x40;
            Assert.Throws<SnapshotException>(() => Snapshot.Parse(flipped));
        }
        for (int length = 0; length < good.Length; length++)
            Assert.Throws<SnapshotException>(() => Snapshot.Parse(good[..length]));
    }

    [Fact]
    public void Another_format_version_is_told_apart_from_damage()
    {
        byte[] file = Sample().ToBytes();
        BitConverter.TryWriteBytes(file.AsSpan(8), Snapshot.FormatVersion + 1);
        Assert.Throws<SnapshotVersionException>(() => Snapshot.Parse(file));
    }

    [Fact]
    public void A_missing_section_is_refused()
    {
        Assert.Throws<SnapshotException>(() => Sample().Section("NOPE"));
    }

    [Fact]
    public void Two_snapshots_name_the_sections_where_they_differ()
    {
        var other = new Snapshot
        {
            GameVersion = "v0.1.0 (test)", Level = 8, Edition = DataEdition.AnniversaryEdition, Tick = 1234,
            Sections = new[] { ("ROWS", new byte[] { 1, 2, 4 }), ("HOST", Array.Empty<byte>()) },
        };
        Assert.Equal(new[] { "ROWS" }, Sample().DifferingSections(other));
    }
}
