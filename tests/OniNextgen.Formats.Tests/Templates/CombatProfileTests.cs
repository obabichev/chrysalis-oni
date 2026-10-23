using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class CombatProfileTests
{
    private static readonly CombatProfile Guard = new(14, "Alarm Guard",
        new[] { CombatBehavior.FiringCharge, CombatBehavior.HoldAndFire, CombatBehavior.Melee, CombatBehavior.Stare, CombatBehavior.RunForAlarm },
        180, MeleeOverride.MediumRange, NoGunBehavior.Retreat, 35, 1000, new CombatPanic(Hurt: 1200, GunFire: 900, Melee: 500, Sight: 400),
        new CombatAlarm(310, 85, 5, 31, 361));

    private static InstanceFile Level0(params CombatProfile[] profiles)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        AiPayloads.AddCombatBina(b, raw, profiles);
        return InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));
    }

    [Fact]
    public void Reads_a_profile_field_by_field()
    {
        var read = CombatProfiles.Read(Level0(Guard, Guard with { Id = 207, Name = "Sniper" }));

        Assert.Equal(new[] { 14, 207 }, read.Keys.Order());
        var p = read[14];
        Assert.Equal((14, "Alarm Guard"), (p.Id, p.Name));
        Assert.Equal(Guard.Behaviors, p.Behaviors);
        Assert.Equal((180f, 35f, 1000f), (p.MediumRange, p.ShortRange, p.PursuitDistance));
        Assert.Equal((MeleeOverride.MediumRange, NoGunBehavior.Retreat), (p.MeleeOverride, p.NoGun));
        Assert.Equal(Guard.Panic, p.Panic);
        Assert.Equal(Guard.Alarm, p.Alarm);
        Assert.Equal(CombatBehavior.Melee, p.Behavior(CombatRange.ShortRange));
        Assert.Equal(CombatBehavior.RunForAlarm, p.Behavior(CombatRange.LongRetreat));
        Assert.Equal("Sniper", read[207].Name);
    }

    [Fact]
    public void Enums_decode_by_their_stored_values()
    {
        var o = AiPayloads.CombatObject(Guard);
        BitConverter.GetBytes(13u).CopyTo(o, 0x68);    // long range: MuroThunderbolt
        BitConverter.GetBytes(12u).CopyTo(o, 0x6C);    // medium: MutantMuroMelee
        BitConverter.GetBytes(5u).CopyTo(o, 0x80);     // AlwaysMelee
        BitConverter.GetBytes(2u).CopyTo(o, 0x84);     // RunForAlarm
        BitConverter.GetBytes(600).CopyTo(o, 0x90);    // stored order: melee, gunfire, sight, hurt
        BitConverter.GetBytes(700).CopyTo(o, 0x94);
        BitConverter.GetBytes(800).CopyTo(o, 0x98);
        BitConverter.GetBytes(900).CopyTo(o, 0x9C);

        var p = CombatProfiles.ReadObject(Objc.Parse(PlacementPayloads.ObjectList(o), "t").Objects[0], "t");

        Assert.Equal((CombatBehavior.MuroThunderbolt, CombatBehavior.MutantMuroMelee), (p.Behaviors[0], p.Behaviors[1]));
        Assert.Equal((MeleeOverride.AlwaysMelee, NoGunBehavior.RunForAlarm), (p.MeleeOverride, p.NoGun));
        Assert.Equal(new CombatPanic(Hurt: 900, GunFire: 700, Melee: 600, Sight: 800), p.Panic);
        Assert.Equal((2, 3, 4, 11), ((int)CombatBehavior.HoldAndFire, (int)CombatBehavior.FiringCharge, (int)CombatBehavior.Melee,
            (int)CombatBehavior.RunForAlarm));
        Assert.Equal((1, 3), ((int)MeleeOverride.IfPunched, (int)MeleeOverride.ShortRange));
    }

    [Fact]
    public void A_short_object_or_a_level0_without_profiles()
    {
        var o = AiPayloads.CombatObject(Guard)[..0xB0];
        var parsed = Objc.Parse(PlacementPayloads.ObjectList(o), "t").Objects[0];

        Assert.Contains("expected 180", Assert.Throws<OniFormatException>(() => CombatProfiles.ReadObject(parsed, "t")).Message);
        Assert.Empty(CombatProfiles.Read(InstanceFile.Parse("level0_Final.dat", new DatFileBuilder().Build())));
        Assert.Contains("appears twice", Assert.Throws<OniFormatException>(() => CombatProfiles.Read(Level0(Guard, Guard))).Message);
    }

    [Fact]
    public void Unknown_id_falls_back_to_the_built_in_profile_with_one_warning()
    {
        var data = LevelWorlds.Data(combatProfiles: new Dictionary<int, CombatProfile> { [14] = Guard });
        var warnings = new List<string>();

        Assert.Same(Guard, data.CombatProfile(14, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(-1, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(99, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(99, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(98));

        Assert.Equal(new[] { "combat profile 99 does not exist; using the built-in settings" }, warnings);
        var b = CombatProfile.BuiltIn;
        Assert.All(b.Behaviors, x => Assert.Equal(CombatBehavior.HoldAndFire, x));
        Assert.Equal((40f, 200f, 200f, MeleeOverride.ShortRange, NoGunBehavior.Melee),
            (b.ShortRange, b.MediumRange, b.PursuitDistance, b.MeleeOverride, b.NoGun));
        Assert.Equal(new CombatPanic(Hurt: 1200, GunFire: 900, Melee: 600, Sight: 600), b.Panic);
        Assert.Equal(new CombatAlarm(300, 80, 0, 30, 360), b.Alarm);
    }
}
