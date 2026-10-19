using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class WeaponPlacementTests
{
    private static InstanceFile Level(Action<DatFileBuilder, RawBlob> add)
    {
        var b = new DatFileBuilder();
        var raw = new RawBlob();
        add(b, raw);
        return InstanceFile.Parse("level1_Final.dat", b.Build(), raw.ToRawFile("level1_Final.raw"));
    }

    [Fact]
    public void Reads_WEAP_name_and_transform()
    {
        var level = Level((b, raw) => PlacementPayloads.AddObjects(b, raw, PlacementLoader.WeaponBinaryName,
            PlacementPayloads.WeaponObject(11, "w3_phr", new Vector3(-12.5f, 30, 410)),
            PlacementPayloads.WeaponObject(12, "w5_sbg", new Vector3(1, 2, 3), editorFlags: 1)));

        var weapons = PlacementLoader.ReadWeapons(level);

        Assert.Equal(new[]
        {
            new WeaponPlacement(11, "w3_phr", new Vector3(-12.5f, 30, 410), new Vector3(0, 90, 0), 0),
            new WeaponPlacement(12, "w5_sbg", new Vector3(1, 2, 3), new Vector3(0, 90, 0), 1),
        }, weapons);
        Assert.Empty(PlacementLoader.ReadPowerUps(level));
        Assert.Empty(PlacementLoader.Read(level));
    }

    [Fact]
    public void Reads_PWRU_kinds_in_reading_order()
    {
        var codes = new[] { "AMMB", "AMME", "HYPO", "SHLD", "INVI", "ALSI" };
        var level = Level((b, raw) => PlacementPayloads.AddObjects(b, raw, PlacementLoader.PowerUpBinaryName,
            codes.Select((c, i) => PlacementPayloads.PowerUpObject((uint)(100 + i), c, new Vector3(i, 0, 0))).ToArray()));

        var powerUps = PlacementLoader.ReadPowerUps(level);

        Assert.Equal(new[] { PowerUpKind.Ammo, PowerUpKind.EnergyCell, PowerUpKind.Hypo, PowerUpKind.Shield,
            PowerUpKind.Invisibility, PowerUpKind.Lsi }, powerUps.Select(p => p.Kind));
        Assert.Equal(new uint[] { 100, 101, 102, 103, 104, 105 }, powerUps.Select(p => p.Id));
        Assert.Equal(new Vector3(5, 0, 0), powerUps[5].Position);

        var reversed = Level((b, raw) => PlacementPayloads.AddObjects(b, raw, PlacementLoader.PowerUpBinaryName,
            PlacementPayloads.PowerUpObject(1, "BMMA", Vector3.Zero)));
        Assert.Contains("unknown kind 'BMMA'", Assert.Throws<OniFormatException>(() => PlacementLoader.ReadPowerUps(reversed)).Message);
    }

    [Fact]
    public void Character_ammo_and_spares()
    {
        var level = Level((b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "striker_easy_1", "guard", Vector3.Zero, 0, CharacterFlags.InfiniteAmmo, Weapon: "w2_sap",
                SpareClips: 4, SpareCells: 2, AmmoPercentage: 50),
            new CharSpec(2, "konoko_generic", "char_0", Vector3.Zero, 0, CharacterFlags.IsPlayer, CharacterTeam.Konoko)));

        var placements = PlacementLoader.Read(level);

        var guard = placements[0];
        Assert.Equal((50u, 4, 2, true, true), (guard.AmmoPercentage, guard.SpareClips, guard.SpareCells, guard.InfiniteAmmo, guard.HasWeapon));
        var player = placements[1];
        Assert.Equal((100u, 3, 0, false, true), (player.AmmoPercentage, player.SpareClips, player.SpareCells, player.InfiniteAmmo, player.HasWeapon));
        Assert.Equal("w1_tap", player.Weapon);
    }

    [Fact]
    public void None_weapon_is_unarmed()
    {
        var level = Level((b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "striker_easy_1", "a", Vector3.Zero, 0, Weapon: "none"),
            new CharSpec(2, "striker_easy_1", "b", Vector3.Zero, 0, Weapon: ""),
            new CharSpec(3, "striker_easy_1", "c", Vector3.Zero, 0, Weapon: "w7_scc")));

        Assert.Equal(new[] { false, false, true }, PlacementLoader.Read(level).Select(p => p.HasWeapon));
    }
}
