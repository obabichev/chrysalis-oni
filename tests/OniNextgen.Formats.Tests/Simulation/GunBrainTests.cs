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
}
