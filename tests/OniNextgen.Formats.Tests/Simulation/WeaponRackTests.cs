using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using W = OniNextgen.Formats.Templates.WeaponFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The weapon rack (B in Play, <c>--armory</c>): every real weapon class laid in a row in front of Konoko, full, with
/// two spares of its ammo kind beside it; laying it again replaces the previous rack.
/// </summary>
public class WeaponRackTests
{
    /// <summary>An armory with the 12 class names of the data (w1_tap … w12_ba2), in shuffled order; cells for some.</summary>
    private static Armory Armory()
    {
        string[] names = { "w12_ba2", "w3_phr", "w1_tap", "w10_sni", "w2_sap", "w11_ba1", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc",
            "w8_mbo", "w9_scr" };
        string[] cells = { "w3_phr", "w4_psm", "w6_vdg", "w9_scr", "w11_ba1", "w12_ba2" };
        var weapons = names.ToDictionary(n => n, n => WeaponClasses.Make(n, 10, cells.Contains(n) ? W.UsesCells : W.None,
            new[] { WeaponClasses.Slot(n + "_e01", 3, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }));
        return new Armory(weapons, ParticleLibrary.Empty);
    }

    [Fact]
    public void Real_weapons_skip_the_unused_sniper_and_the_beam_in_number_order()
    {
        Assert.Equal(new[] { "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc", "w8_mbo", "w9_scr", "w11_ba1" },
            Armory().RealWeapons);
    }

    [Fact]
    public void Lays_every_real_weapon_full_in_a_row_ahead_with_two_spares_of_its_kind()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);   // facing +Z: ahead is +Z, her right is −X
        var armory = Armory();
        var rack = new WeaponRack();
        var items = rack.Lay(d.World, armory, k);

        var weapons = items.Where(i => i.Weapon is not null).ToList();
        Assert.Equal(armory.RealWeapons, weapons.Select(i => i.Weapon!.Class.Name));
        Assert.All(weapons, i => Assert.Equal(i.Weapon!.Class.Data.MaxShots, i.Weapon.Magazine));
        Assert.Equal(30, items.Count);
        Assert.Equal(items, d.World.Items);

        // A row across her facing, WeaponRack.Ahead in front, Spacing apart, centred, w1 on her left (+X).
        for (int n = 0; n < weapons.Count; n++)
        {
            var p = weapons[n].Position;
            Assert.Equal(WeaponRack.Ahead, p.Z, 3);
            Assert.Equal((weapons.Count - 1) / 2f * WeaponRack.Spacing - n * WeaponRack.Spacing, p.X, 3);
            Assert.True(p.Y > k.Position.Y);   // above the floor: it falls there
        }

        // Two spares next to each weapon, of its kind: ballistic clips, or energy cells for the cell weapons.
        for (int n = 0; n < weapons.Count; n++)
        {
            var weapon = weapons[n];
            var spares = items.Where(i => i.PowerUp is not null).Where(i => Vector2.Distance(new(i.Position.X, i.Position.Z),
                new(weapon.Position.X, weapon.Position.Z)) < WeaponRack.Spacing / 2).ToList();
            Assert.Equal(2, spares.Count);
            var kind = weapon.Weapon!.Class.UsesCells ? PowerUpKind.EnergyCell : PowerUpKind.Ammo;
            Assert.All(spares, s => Assert.Equal(kind, s.PowerUp));
        }

        d.Run(60);   // everything falls to the floor and stays (never fades)
        Assert.All(items, i => Assert.True(i.Landed && !i.Gone));
        Assert.All(items, i => Assert.True(float.IsPositiveInfinity(i.FadeLeft)));
    }

    [Fact]
    public void The_row_turns_with_her_facing()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, MathF.PI / 2);   // facing +X: her right is +Z, her left −Z
        var weapons = new WeaponRack().Lay(d.World, Armory(), k).Where(i => i.Weapon is not null).ToList();
        Assert.All(weapons, w => Assert.Equal(WeaponRack.Ahead, w.Position.X, 3));
        Assert.True(weapons[0].Position.Z < weapons[^1].Position.Z);   // w1 on her left
        Assert.All(weapons, w => Assert.Equal(MathF.PI / 2, w.Facing, 4));
    }

    [Fact]
    public void Laying_it_again_replaces_the_rack_but_not_what_was_picked_up()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var rack = new WeaponRack();
        var first = rack.Lay(d.World, Armory(), k);
        d.World.RemoveItem(first[0]);   // picked up
        var second = rack.Lay(d.World, Armory(), k);
        Assert.Equal(second, d.World.Items);
        Assert.All(first, i => Assert.True(i.Gone));
        Assert.Equal(30, d.World.Items.Count);
    }
}
