using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using B = OniNextgen.Formats.Templates.CombatBehavior;
using R = OniNextgen.Formats.Templates.CombatRange;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>CMBT bands and behaviours (ai.md §4.1; rulings "Bands", "Behaviours of the bands", "The melee switch as the original asks it").</summary>
public class CombatChoiceTests
{
    /// <summary>Short 40, medium 120, the behaviours in stored order (long, medium, short, medium retreat, long retreat).</summary>
    internal static CombatProfile Profile(B l, B m, B s, B mr, B lr, MeleeOverride when = MeleeOverride.None,
        NoGunBehavior noGun = NoGunBehavior.Melee) =>
        CombatProfile.BuiltIn with { Behaviors = new[] { l, m, s, mr, lr }, ShortRange = 40, MediumRange = 120, MeleeOverride = when, NoGun = noGun };

    /// <summary>CMBT 0 Stand_and_Fire, 6 Pursuit and 14 Alarm Guard as ai.md §4.1 / §8 give them.</summary>
    internal static readonly CombatProfile StandAndFire = Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.IfPunched);
    internal static readonly CombatProfile Pursuit = Profile(B.FiringCharge, B.FiringCharge, B.HoldAndFire, B.FiringCharge, B.FiringCharge);
    internal static readonly CombatProfile AlarmGuard = Profile(B.FiringCharge, B.HoldAndFire, B.Melee, B.HoldAndFire, B.FiringCharge);

    [Fact]
    public void Retreat_variants_apply_only_moving_outwards_and_bands_are_rechecked_every_5_ticks()
    {
        var p = StandAndFire;
        Assert.Equal(R.ShortRange, CombatBands.Next(p, 39.9f, null));
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 40, null));
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 119.9f, null));
        Assert.Equal(R.LongRange, CombatBands.Next(p, 120, null));
        Assert.Equal(R.MediumRetreat, CombatBands.Next(p, 60, R.ShortRange));
        Assert.Equal(R.MediumRetreat, CombatBands.Next(p, 60, R.MediumRetreat));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.ShortRange));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.MediumRange));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.MediumRetreat));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.LongRetreat));
        Assert.Equal(R.LongRange, CombatBands.Next(p, 200, R.LongRange));
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 60, R.LongRetreat));    // coming nearer ends the retreat
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 60, R.LongRange));
        Assert.Equal(R.ShortRange, CombatBands.Next(p, 30, R.MediumRetreat));
        Assert.Equal(AiBrain.CombatCheckPeriod, 5);
    }

    [Fact]
    public void The_band_behaviour_picks_the_mode_for_an_armed_ai()
    {
        int never = int.MaxValue;
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(StandAndFire, R.LongRange, true, false, never));
        Assert.Equal(CombatMode.Charge, CombatChoice.Choose(Pursuit, R.LongRange, true, false, never));
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(Pursuit, R.ShortRange, true, false, never));
        Assert.Equal(CombatMode.Charge, CombatChoice.Choose(Pursuit, R.LongRetreat, true, false, never));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(AlarmGuard, R.ShortRange, true, false, never));
        var stare = Profile(B.Stare, B.Stare, B.Stare, B.Stare, B.Stare);
        Assert.Equal(CombatMode.Stare, CombatChoice.Choose(stare, R.MediumRange, true, false, never));
        var none = Profile(B.None, B.None, B.None, B.None, B.None);
        Assert.Equal(CombatMode.Stare, CombatChoice.Choose(none, R.MediumRange, true, false, never));
        var alarm = Profile(B.RunForAlarm, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire);
        Assert.Equal(CombatMode.RunForAlarm, CombatChoice.Choose(alarm, R.LongRange, true, false, never));
    }

    [Fact]
    public void The_boss_behaviours_have_their_modes()
    {
        const int never = int.MaxValue;
        var barabas = Profile(B.BarabasAdvance, B.BarabasShoot, B.BarabasMelee, B.BarabasShoot, B.BarabasAdvance);
        Assert.Equal(CombatMode.BossAdvance, CombatChoice.Choose(barabas, R.LongRange, true, false, never));
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(barabas, R.MediumRange, true, false, never));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(barabas, R.ShortRange, true, false, never));   // cannon in hand too
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(barabas, R.ShortRange, false, false, never));
        var ninja = Profile(B.SuperNinjaFireball, B.SuperNinjaAdvance, B.SuperNinjaMelee, B.SuperNinjaAdvance, B.SuperNinjaFireball);
        Assert.Equal(CombatMode.Fireball, CombatChoice.Choose(ninja, R.LongRange, false, false, never));
        Assert.Equal(CombatMode.Teleport, CombatChoice.Choose(ninja, R.MediumRange, false, false, never));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(ninja, R.ShortRange, false, false, never));
        var muro = Profile(B.MuroThunderbolt, B.MutantMuroMelee, B.MutantMuroMelee, B.MutantMuroMelee, B.MuroThunderbolt);
        Assert.Equal(CombatMode.Thunderbolt, CombatChoice.Choose(muro, R.LongRange, false, false, never));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(muro, R.MediumRange, false, false, never));
    }

    [Fact]
    public void An_armed_ai_asks_the_melee_switch_only_when_too_close_to_shoot()
    {
        // [L] the original asks it of an armed AI only when it stands too close to shoot.
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(StandAndFire, R.ShortRange, true, tooClose: false, 0));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(StandAndFire, R.ShortRange, true, tooClose: true, 0));
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(StandAndFire, R.ShortRange, true, tooClose: true, MeleeSwitch.PunchedTicks));
        var always = Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.AlwaysMelee);
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(always, R.LongRange, true, false, int.MaxValue));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(always, R.LongRange, true, true, int.MaxValue));
    }

    [Fact]
    public void An_ai_without_a_usable_gun_asks_the_switch_first_then_goes_to_its_no_gun_behaviour()
    {
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(StandAndFire, R.LongRange, false, false, 10));      // punched
        Assert.Equal(CombatMode.NoGun, CombatChoice.Choose(StandAndFire, R.LongRange, false, false, int.MaxValue));
        var retreat = Profile(B.Stare, B.Stare, B.Stare, B.Stare, B.Stare, noGun: NoGunBehavior.Retreat);
        Assert.Equal(CombatMode.NoGun, CombatChoice.Choose(retreat, R.ShortRange, false, false, int.MaxValue));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(AlarmGuard, R.ShortRange, false, false, int.MaxValue)); // the band says Melee
        Assert.True(MeleeSwitch.Says(StandAndFire, R.LongRange, 0));
        Assert.False(MeleeSwitch.Says(StandAndFire, R.LongRange, 240));
        Assert.True(MeleeSwitch.Says(Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.MediumRange), R.MediumRetreat, int.MaxValue));
        Assert.False(MeleeSwitch.Says(Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.IfAttackOpportunity), R.ShortRange, 0));
    }
}
