using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The range check's gun-AI partner (5b-4 Task 9).</summary>
public class GunBrainTests
{
    private static (CombatDriver D, Fighter K, Fighter P, GunBrain Brain) Range(CombatProfile combat, float distance)
    {
        var brain = new GunBrain(combat, null, 3, DifficultyFactors.Normal);
        var (d, k, p) = GunAiTests.Range(WeaponClasses.Smg(), distance, brain, GunAiTests.Striker);
        return (d, k, p, brain);
    }

    [Fact]
    public void A_hold_and_fire_partner_shoots_and_a_charging_one_charges_then_holds()
    {
        var (d, _, _, brain) = Range(CombatChoiceTests.StandAndFire, 100);
        d.Run(300);
        Assert.True(brain.Gun.Pulls >= 3);
        Assert.True(brain.ModeTicks[CombatMode.Shoot] > 250);
        var (d2, k2, p2, charger) = Range(CombatChoiceTests.Pursuit, 300);
        d2.Run(600);
        Assert.True(charger.ModeTicks.GetValueOrDefault(CombatMode.Charge) > 0);
        Assert.InRange(Vector2.Distance(p2.Ground, k2.Ground), GunAi.ChargeMin - 3, GunAi.ChargeMax + 3);
    }

    [Fact]
    public void Holding_fire_it_stares_and_never_pulls()
    {
        var (d, _, p, brain) = Range(CombatChoiceTests.StandAndFire, 100);
        brain.HoldFire = true;
        d.Run(300);
        Assert.Equal(0, p.Weapon!.ShotsFired);
        Assert.Equal("stare", brain.Gun.Activity);
        brain.HoldFire = false;
        d.Run(120);
        Assert.True(p.Weapon.ShotsFired > 0);
    }

    [Fact]
    public void A_partner_that_lost_its_gun_picks_up_the_one_at_its_feet()
    {
        // Measured on real data (Task 9): a knockdown drops the gun; without this the partner fought on unarmed.
        var (d, _, p, _) = Range(CombatChoiceTests.StandAndFire, 100);
        p.Drop();
        d.RunUntil(() => p.Armed, 300);
        Assert.False(p.Weapon!.Empty);
    }

    [Fact]
    public void A_partner_closing_in_stops_at_a_ledge()
    {
        // Review M5: the range partner has no navigation: it stops where the ground does.
        var d = new CombatDriver(new BoxCollisionWorld().Add(new Vector3(-400, -50, -400), new Vector3(400, -40, 400))
            .Add(new Vector3(-400, -10, 40), new Vector3(400, 0, 400)), null, WeaponClasses.Library());
        d.Add(new Vector3(0, -40, -30), 0, setup: CombatDriver.KonokoArmed);
        var gun = WeaponClasses.Make("short", 30, OniNextgen.Formats.Templates.WeaponFlags.Automatic,
            new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }, mode: WeaponClasses.Mode(maxDistance: 50));
        var p = d.Add(new Vector3(0, 0, 60), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        p.Arm(new Weapon(gun, 30, true));
        p.Brain = new GunBrain(CombatChoiceTests.StandAndFire, null, 3, DifficultyFactors.Normal);
        d.Run(600);
        Assert.True(p.Position.Y > -1, $"at {p.Position}");
    }
}
