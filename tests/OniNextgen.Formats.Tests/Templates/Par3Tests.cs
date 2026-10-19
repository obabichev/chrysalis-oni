using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using OniNextgen.Formats;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class Par3Tests
{
    private static ParticleClassRecord Read(byte[] block) => Par3.Read(block, "test_p01", "t.raw");

    /// <summary>Byte offset of action <paramref name="index"/> in a block written from <paramref name="r"/>.</summary>
    private static int ActionAt(ParticleClassRecord r, int index) =>
        Par3.HeaderSize + r.Variables.Count * Par3.VariableSize + index * Par3.ActionSize;

    private static int EmitterAt(ParticleClassRecord r, int index) =>
        ActionAt(r, r.Actions.Count) + index * Par3.EmitterSize;

    [Fact]
    public void Round_trips_a_class_through_Par3Writer()
    {
        var expected = Par3Writer.Sample();

        var actual = Read(Par3Writer.Write(expected));

        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
    }

    [Fact]
    public void Every_value_kind_decodes()
    {
        var kinds = new[]
        {
            new ParticleValue(ParticleValueKind.Int16, 7, 0, 0, 0, null),
            new ParticleValue(ParticleValueKind.Int16Random, 2, 9, 0, 0, null),
            ParticleValue.Float(1.5f), ParticleValue.Random(8, 10), ParticleValue.BellCurve(2, 3),
            ParticleValue.Instance("hitfle_e01"), ParticleValue.Color(0x80FF8000),
            new ParticleValue(ParticleValueKind.ColorRandom, 0, 0, 0xFF000000, 0xFFFFFFFF, null),
            new ParticleValue(ParticleValueKind.ColorBellCurve, 0, 0, 0x10203040, 0x50607080, null),
            ParticleValue.Int(-3), new ParticleValue(ParticleValueKind.TimeCycle, 2, 0.5f, 0, 0, null),
            ParticleValue.Variable("speed"),
        };
        var record = Par3Writer.Sample() with
        {
            Variables = kinds.Select((k, i) => new ParticleVariable($"v{i}", ParticleVariableType.Float, k)).ToArray(),
        };
        var block = Par3Writer.Write(record);
        // Tint as stored on disk: bytes B G R A of 0xE5FFA600 (w1_tap_p01's "255 166 0 229").
        Assert.Equal(new byte[] { 0x00, 0xA6, 0xFF, 0xE5 }, block[(0x140 + 2 * Par3.ValueSize + 4)..(0x140 + 2 * Par3.ValueSize + 8)]);
        // Probability 32768 and link codes 0, 1, 10, 5 straight into the emitter records.
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(EmitterAt(record, 0) + 0x4A), 32768);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(EmitterAt(record, 2) + 0x50), 5);

        var r = Read(block);

        // The Int16 kinds are filler in the data (OniSplit drops them as well): they read as no value.
        Assert.Equal(new[] { ParticleValue.None, ParticleValue.None }.Concat(kinds.Skip(2)), r.Variables.Select(v => v.Initial));
        Assert.Equal(0xE5FFA600u, r.Tint.ColorA);
        Assert.Equal(32768 / 65535f, r.Emitters[0].Probability);
        Assert.Equal(0.2f, r.Emitters[1].Probability);
        Assert.Equal(new[] { new EmitterLink(EmitterLinkKind.None, -1), new EmitterLink(EmitterLinkKind.This, -1),
            new EmitterLink(EmitterLinkKind.Emitter, 3) }, r.Emitters.Select(e => e.LinkTo));
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(EmitterAt(record, 2) + 0x50), 10);
        Assert.Equal(new EmitterLink(EmitterLinkKind.Link, -1), Read(block).Emitters[2].LinkTo);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(EmitterAt(record, 2) + 0x50), 11);
        Assert.Throws<OniFormatException>(() => Read(block));
        Assert.True(r.MaxContrailDistance.IsNone);
        Assert.Equal(ParticleValue.None, r.MaxContrailDistance);
    }

    [Fact]
    public void Event_ranges_slice_the_action_array()
    {
        var record = Par3Writer.Sample();
        var block = Par3Writer.Write(record);

        var r = Read(block);

        Assert.Equal(new[] { ParticleEvent.Update, ParticleEvent.Pulse, ParticleEvent.HitWall, ParticleEvent.HitCharacter },
            r.Events.Select(e => e.Event));
        Assert.Equal(new[] { ParticleActionType.ImpactEffect, ParticleActionType.Chop },
            r.ActionsOf(ParticleEvent.HitWall).Select(a => a.Type));
        Assert.Equal(ParticleActionType.EmitParticles, Assert.Single(r.ActionsOf(ParticleEvent.Pulse)).Type);
        Assert.Empty(r.ActionsOf(ParticleEvent.Die));

        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(0x20 + 4 * (int)ParticleEvent.Die + 2), 7);
        var ex = Assert.Throws<OniFormatException>(() => Read(block));
        Assert.Contains("Die range 0..7 outside 6 actions", ex.Message);
    }

    [Fact]
    public void Action_outputs_come_before_inputs_and_slots_have_no_gaps()
    {
        var record = Par3Writer.Sample();
        var block = Par3Writer.Write(record);

        var animate = Read(block).Actions[1];

        Assert.Equal(ParticleActionType.AnimateToValue, animate.Type);
        Assert.Equal(new[] { "shortening" }, animate.Outputs);
        Assert.Equal(new[] { ParticleValue.Float(-22.5f), ParticleValue.Float(0) }, animate.Inputs);

        // A reference in slot 1 after an empty slot 0.
        var gap = (byte[])block.Clone();
        int at = ActionAt(record, 1);
        gap.AsSpan(at + 0x08, 16).Clear();
        Encoding.ASCII.GetBytes("shortening").CopyTo(gap, at + 0x08 + 24);
        Assert.Contains("empty variable reference slot before slot 1", Assert.Throws<OniFormatException>(() => Read(gap)).Message);

        // A value in slot 2 after an empty slot 1 (type 0 with an empty name = no value).
        gap = (byte[])block.Clone();
        gap.AsSpan(at + 0xC8 + Par3.ValueSize, Par3.ValueSize).Clear();
        BinaryPrimitives.WriteInt32LittleEndian(gap.AsSpan(at + 0xC8 + 2 * Par3.ValueSize), (int)ParticleValueKind.Float);
        Assert.Contains("empty value slot before slot 2", Assert.Throws<OniFormatException>(() => Read(gap)).Message);
    }

    [Theory]
    [InlineData(0x100u, 0x8000000u | 0x800000u, ParticleDisplayType.Geometry)]
    [InlineData(0x40u, 0x8000000u | 0x800000u, ParticleDisplayType.Vector)]
    [InlineData(0x40u, 0x800000u, ParticleDisplayType.Decal)]
    [InlineData(0u, 0u, ParticleDisplayType.Sprite)]
    [InlineData(2u << 5, 0u, ParticleDisplayType.Beam)]
    [InlineData(5u << 5, 0u, ParticleDisplayType.OrientedContrail)]
    [InlineData(7u << 5, 0x2000000u, ParticleDisplayType.Discus)]
    public void Display_type_follows_the_flag_precedence(uint flags1, uint flags2, ParticleDisplayType expected)
    {
        var record = Par3Writer.Sample() with { Flags1 = (ParticleFlags1)flags1, Flags2 = (ParticleFlags2)flags2 };

        Assert.Equal(expected, Read(Par3Writer.Write(record)).DisplayType);
    }

    [Fact]
    public void Wrong_version_or_tag_is_a_format_error()
    {
        var record = Par3Writer.Sample();

        var version = Assert.Throws<OniFormatException>(() => Read(Par3Writer.Write(record, version: 17)));
        Assert.Contains("version 17, expected 18", version.Message);

        var block = Par3Writer.Write(record);
        Encoding.ASCII.GetBytes("DBMT").CopyTo(block, 0);
        Assert.Contains("not a PAR3 block", Assert.Throws<OniFormatException>(() => Read(block)).Message);

        var truncated = Par3Writer.Write(record)[..^1];
        Assert.Throws<OniFormatException>(() => Read(truncated));
    }
}
