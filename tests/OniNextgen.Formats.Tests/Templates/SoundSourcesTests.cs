using System.Numerics;
using System.Text;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class SoundSourcesTests
{
    /// <summary>A SNDG object: header, ambient name, shape tag, the shape's floats, then volume and pitch, padded to 0x68.</summary>
    private static ObjcObject Sndg(uint id, string ambient, Tag shape, params float[] values)
    {
        var d = LevelObjectPayloads.Object(PlacedSounds.Id, id, new Vector3(10, 20, 30), Vector3.Zero, PlacedSounds.Size);
        Encoding.Latin1.GetBytes(ambient).CopyTo(d, 0x24);
        BitConverter.GetBytes(shape.Value).CopyTo(d, 0x44);
        for (int i = 0; i < values.Length; i++) BitConverter.GetBytes(values[i]).CopyTo(d, 0x48 + i * 4);
        return Objc.Parse(PlacementPayloads.ObjectList(d), "t").Objects[0];
    }

    [Fact]
    public void A_box_volume_reads_its_extent_then_volume_and_pitch()
    {
        var s = PlacedSounds.Read(Sndg(8653, "roomtone_small02", PlacedSounds.BoxTag, -69, -91.5f, -182.5f, 69, 91.5f, 182.5f, 0.5f, 0.8f), "t");

        Assert.Equal((8653u, "roomtone_small02", SoundVolumeShape.Box), (s.ObjectId, s.Ambient, s.Shape));
        Assert.Equal(new Vector3(10, 20, 30), s.Position);
        Assert.Equal((new Vector3(-69, -91.5f, -182.5f), new Vector3(69, 91.5f, 182.5f)), (s.BoxMin, s.BoxMax));
        Assert.Equal((0.5f, 0.8f), (s.Volume, s.Pitch));
    }

    [Fact]
    public void A_sphere_volume_stores_volume_and_pitch_right_after_its_radii()
    {
        var s = PlacedSounds.Read(Sndg(8663, "TransBox", PlacedSounds.SphereTag, 10, 25, 1, 0.6f), "t");

        Assert.Equal((SoundVolumeShape.Sphere, 10f, 25f, 1f, 0.6f), (s.Shape, s.InnerRadius, s.OuterRadius, s.Volume, s.Pitch));
        Assert.Equal((Vector3.Zero, Vector3.Zero), (s.BoxMin, s.BoxMax));
    }

    [Fact]
    public void An_unknown_volume_type_is_a_format_error()
    {
        Assert.Contains("unknown volume type", Assert.Throws<OniFormatException>(() =>
            PlacedSounds.Read(Sndg(1, "x", Tag.Parse("CUBE"), 1, 2), "t")).Message);
    }

    /// <summary>A SABD table: DBAS, SAFT (version), SAVT (variant), SASA × n; each chunk a plain-text tag and an int32 size.</summary>
    public static byte[] SabdData(string variant, params SoundAnimationEntry[] entries)
    {
        var body = new MemoryStream();
        void Chunk(string tag, byte[] payload)
        {
            body.Write(Encoding.ASCII.GetBytes(tag));
            body.Write(BitConverter.GetBytes(payload.Length));
            body.Write(payload);
        }
        byte[] Name(string s)
        {
            var b = new byte[32];
            Encoding.Latin1.GetBytes(s).CopyTo(b, 0);
            return b;
        }
        Chunk("SAFT", BitConverter.GetBytes(6));
        Chunk("SAVT", Name(variant));
        foreach (var e in entries)
            Chunk("SASA", BitConverter.GetBytes(e.Frame).Concat(Name(e.Modifier)).Concat(Name(e.Type)).Concat(Name(e.Animation))
                .Concat(Name(e.Impulse)).ToArray());
        var inner = body.ToArray();
        return Encoding.ASCII.GetBytes("DBAS").Concat(BitConverter.GetBytes(inner.Length)).Concat(inner).ToArray();
    }

    [Fact]
    public void A_sound_animation_table_reads_its_variant_and_assignments()
    {
        var entries = new[]
        {
            new SoundAnimationEntry(45, "Any", "Animation", "KONOKOidle_spec3", "kon_snz"),
            new SoundAnimationEntry(0, "Heavy Damage", "Kick", "", "heavy_leg"),
        };

        var table = Sabd.Read(SabdData("Konoko", entries), "t");

        Assert.Equal("Konoko", table.Variant);
        Assert.Equal(entries, table.Entries);
        Assert.Empty(Sabd.Read(SabdData("Empty"), "t").Entries);
        var broken = SabdData("Konoko", entries);
        broken[^140] = (byte)'X';   // the second SASA tag
        Assert.Contains("expected SASA", Assert.Throws<OniFormatException>(() => Sabd.Read(broken, "t")).Message);
    }

    [Fact]
    public void Game_settings_event_sounds_keep_their_slot_order()
    {
        var w = new PayloadWriter().At(0x7D8);
        string[] events = { "", "door_fail", "door_lock", "", "use_hypo", "", "inventory_fail", "receive_ammo", "receive_cell",
            "receive_hypo", "receive_lsi", "compass", "objective_new", "objective_prompt", "objective_complete", "autosave", "", "" };
        foreach (var e in events) w.FixedString(e, 32);
        foreach (var c in new[] { "health_low", "health_over", "shield", "invis", "" }) w.FixedString(c, 32);
        var b = new DatFileBuilder();
        b.Add("ONGS", GameSettingsSounds.InstanceName, w.ToArray());
        using var level0 = InstanceFile.Parse("level0_Final.dat", b.Build());

        var sounds = GameSettingsSounds.Read(level0);

        Assert.Equal(events, sounds.Events);
        Assert.Equal("door_fail", sounds.Of(GameSoundEvent.DoorFail));
        Assert.Equal("autosave", sounds.Of(GameSoundEvent.Autosave));
        Assert.Equal("objective_new", sounds.Of(GameSoundEvent.ObjectiveNew));
        Assert.Equal(new[] { "health_low", "health_over", "shield", "invis", "" }, sounds.Conditions);
        Assert.Null(GameEventSounds.Empty.Of(GameSoundEvent.UseHypo));
    }

    [Fact]
    public void Class_sounds_read_the_pain_block_and_the_animation_impacts()
    {
        var w = new PayloadWriter().At(0x094).Single(0.5f).FixedString("hurt_l", 32).FixedString("hurt_m", 32)
            .FixedString("hurt_h", 32).FixedString("death", 32).At(0x434).Int32(Link.Encode(1)).At(0x444).FixedString("Light", 16);
        for (int i = 0; i < Oncc.AnimationImpactCount; i++) w.FixedString($"Impact_{i}", 128).UInt16(0xFFFF);
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCtest", w.At(Oncc.MinSize).ToArray());
        b.AddPlaceholder("ONCV", "ONCVkonoko");
        using var level0 = InstanceFile.Parse("level0_Final.dat", b.Build());

        var s = Oncc.ReadSounds(new InstanceRef(level0, 0));

        Assert.Equal(("hurt_l", "hurt_m", "hurt_h", "death", 0.5f), (s.HurtLight, s.HurtMedium, s.HurtHeavy, s.Death, s.MinHurtVolume));
        Assert.Equal(("Light", "konoko"), (s.ImpactModifier, s.Variant));
        Assert.Equal(Enumerable.Range(0, 15).Select(i => $"Impact_{i}"), s.AnimationImpacts);
    }

    [Fact]
    public void Variants_chain_to_their_parents_and_the_lookup_skips_variants_without_a_table()
    {
        var b = new DatFileBuilder();
        int any = b.Add("ONCV", "ONCVany", new PayloadWriter().At(0x08).Int32(0).FixedString("", 64).ToArray());
        int striker = b.Add("ONCV", "ONCVstriker", new PayloadWriter().At(0x08).Int32(Link.Encode(any)).FixedString("", 64).ToArray());
        int comguy = b.Add("ONCV", "ONCVcomguy", new PayloadWriter().At(0x08).Int32(Link.Encode(striker)).FixedString("", 64).ToArray());
        b.Add("ONCV", "ONCVninja", new PayloadWriter().At(0x08).Int32(Link.Encode(comguy)).FixedString("", 64).ToArray());
        using var level0 = InstanceFile.Parse("level0_Final.dat", b.Build());

        var parents = CharacterVariants.ReadParents(level0);

        Assert.Equal(new Dictionary<string, string?> { ["any"] = null, ["striker"] = "any", ["comguy"] = "striker", ["ninja"] = "comguy" },
            parents);
        var tables = new[] { new SoundAnimationTable("Any", Array.Empty<SoundAnimationEntry>()),
            new SoundAnimationTable("Comguy", Array.Empty<SoundAnimationEntry>()) };
        var sources = new OniNextgen.Formats.Domain.GameSoundSources
        {
            Placed = Array.Empty<PlacedSound>(),
            Variants = tables.ToDictionary(t => t.Variant, StringComparer.OrdinalIgnoreCase),
            VariantParents = new Dictionary<string, string?>(parents, StringComparer.OrdinalIgnoreCase) { ["any"] = "ninja" },
            Classes = new Dictionary<string, OnccSounds>(),
            Events = GameEventSounds.Empty,
            Ambients = Array.Empty<string>(),
            Impulses = Array.Empty<string>(),
            Issues = Array.Empty<OniNextgen.Formats.Domain.LoadIssue>(),
        };
        Assert.Equal(new[] { "Comguy", "Any" }, sources.VariantChain("NINJA").Select(t => t.Variant));
        // any → ninja makes a cycle: the walk goes once round it and stops.
        Assert.Equal(new[] { "Any", "Comguy" }, sources.VariantChain("striker").Select(t => t.Variant));
        Assert.Empty(OniNextgen.Formats.Domain.GameSoundSources.Empty.VariantChain("konoko"));
    }
}
