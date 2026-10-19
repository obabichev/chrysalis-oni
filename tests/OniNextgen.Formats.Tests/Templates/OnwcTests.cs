using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class OnwcTests
{
    private static InstanceRef Instance(byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add("ONWC", "ONWCw1_test", payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Reads_every_field_at_its_offset()
    {
        var expected = OnwcWriter.Sample();

        var r = Onwc.Read(Instance(OnwcWriter.Write(expected)));

        Assert.Equal(expected with { FiringModes = r.FiringModes, Slots = r.Slots }, r);
        Assert.Equal(expected.FiringModes, r.FiringModes);
        Assert.Equal(expected.Slots, r.Slots);
        Assert.Equal(0x101, r.Normal.Texture);
        Assert.Equal(new Vector3(3.37f, -0.02f, 0.67f), r.Slots[0].Transform.Translation);
        Assert.Equal(75, r.Slots[1].DelayBeforeFiring);
        Assert.Equal(-1, r.Slots[1].TriggeredBy);
    }

    [Fact]
    public void Flags_decode_by_name()
    {
        var payload = OnwcWriter.Write(OnwcWriter.Sample() with { Flags = (WeaponFlags)0x00083E0E });

        var flags = Onwc.Read(Instance(payload)).Flags;

        Assert.Equal(WeaponFlags.NoHolster | WeaponFlags.UsesCells | WeaponFlags.TwoHanded | WeaponFlags.Explosive |
                     WeaponFlags.SecondaryFire | WeaponFlags.BarabbasWeapon | WeaponFlags.Heavy |
                     WeaponFlags.AutoRelease | WeaponFlags.NoFade, flags);
        Assert.Equal("NoHolster UsesCells TwoHanded Explosive SecondaryFire BarabbasWeapon Heavy AutoRelease NoFade",
            OniSplitXml.Names(flags));
    }

    [Fact]
    public void Only_used_slots_and_modes_are_returned()
    {
        var sample = OnwcWriter.Sample();
        var payload = OnwcWriter.Write(sample);
        // Fill unused slot 5 and firing mode 1 with junk: the counts at 0x0CA/0x0CC decide what is read.
        BitConverter.GetBytes(0x12345678).CopyTo(payload, 0x1D8 + 5 * 0x50 + 0x30 - 8);
        BitConverter.GetBytes(7u).CopyTo(payload, 0x0D8 + 0x80 - 8);

        var r = Onwc.Read(Instance(payload));

        Assert.Equal(2, r.Slots.Count);
        Assert.Single(r.FiringModes);
        Assert.True(r.Slots[0].IsShot);
        Assert.False(r.Slots[1].IsShot);
        Assert.True(r.FiringModes[0].NoWildShots);
    }

    [Fact]
    public void Short_instance_is_a_format_error()
    {
        var payload = OnwcWriter.Write(OnwcWriter.Sample())[..(Onwc.Size - 8 - 4)];

        var ex = Assert.Throws<OniFormatException>(() => Onwc.Read(Instance(payload)));

        Assert.Contains("expected 0x720", ex.Message);
    }
}
