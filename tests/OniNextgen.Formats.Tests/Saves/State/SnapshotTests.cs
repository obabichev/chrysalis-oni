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

    // ---- A file whose checksum is right and whose contents lie (review round 1). ----

    private static byte[] Seal(byte[] body)
    {
        ulong h = 14695981039346656037;
        foreach (byte b in body) h = (h ^ b) * 1099511628211;
        return body.Concat(BitConverter.GetBytes(h)).ToArray();
    }

    private static byte[] BodyOf(Snapshot s)
    {
        byte[] file = s.ToBytes();
        return file[..^8];
    }

    // Sample's header: magic 8, version 4, game string (1 + 13), level, edition, tick 12, then the count.
    private const int CountAt = 8 + 4 + 1 + 13 + 12;
    private const int FirstTagAt = CountAt + 4;
    private const int FirstLengthAt = FirstTagAt + 4;

    private static byte[] Edited(Action<byte[]> edit, byte[]? tail = null)
    {
        var body = BodyOf(Sample());
        edit(body);
        return Seal(tail is null ? body : body.Concat(tail).ToArray());
    }

    [Fact]
    public void A_section_longer_than_the_bytes_left_is_refused()
    {
        Assert.Throws<SnapshotException>(() => Snapshot.Parse(Edited(b => BitConverter.TryWriteBytes(b.AsSpan(FirstLengthAt), 100))));
    }

    [Fact]
    public void A_huge_section_length_is_refused_not_allocated()
    {
        Assert.Throws<SnapshotException>(() => Snapshot.Parse(Edited(b => BitConverter.TryWriteBytes(b.AsSpan(FirstLengthAt), int.MaxValue))));
        Assert.Throws<SnapshotException>(() => Snapshot.Parse(Edited(b => BitConverter.TryWriteBytes(b.AsSpan(FirstLengthAt), -1))));
    }

    [Fact]
    public void Bytes_after_the_last_section_are_refused()
    {
        Assert.Throws<SnapshotException>(() => Snapshot.Parse(Edited(_ => { }, new byte[] { 9 })));
    }

    [Fact]
    public void A_negative_or_too_large_section_count_is_refused()
    {
        Assert.Throws<SnapshotException>(() => Snapshot.Parse(Edited(b => BitConverter.TryWriteBytes(b.AsSpan(CountAt), -1))));
        Assert.Throws<SnapshotException>(() => Snapshot.Parse(Edited(b => BitConverter.TryWriteBytes(b.AsSpan(CountAt), 3))));
    }

    [Fact]
    public void A_tag_that_is_not_four_ascii_characters_cannot_be_written()
    {
        foreach (string tag in new[] { "ROWS5", "ROW", "", "RÖWS" })
        {
            var s = new Snapshot { GameVersion = "g", Level = 1, Edition = DataEdition.AnniversaryEdition, Tick = 0, Sections = new[] { (tag, new byte[1]) } };
            Assert.Throws<SnapshotException>(() => s.ToBytes());
        }
    }

    [Fact]
    public void A_tag_that_is_not_ascii_is_refused_on_reading()
    {
        Assert.Throws<SnapshotException>(() => Snapshot.Parse(Edited(b => b[FirstTagAt] = 0xC3)));
    }
}
