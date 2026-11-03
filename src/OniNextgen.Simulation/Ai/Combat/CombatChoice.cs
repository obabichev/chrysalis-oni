using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>What the combat body does this check (ruling "Behaviours of the bands").</summary>
public enum CombatMode { Shoot, Charge, Stare, Melee, NoGun, RunForAlarm }

/// <summary>
/// The combat body's choice every <see cref="AiBrain.CombatCheckPeriod"/> ticks (ai.md §4.1): the band's behaviour
/// Melee fights hand to hand; with a usable gun, HoldAndFire shoots, FiringCharge charges, Stare and None stare,
/// RunForAlarm runs for an alarm, and the melee switch is asked only when it stands too close to shoot [L]; without one
/// the switch is asked first [L], else its no-gun chain (<see cref="CombatMode.NoGun"/>). Boss behaviours, which we do
/// not carry out, hold and fire (armed; BarabasMelee hand to hand) or fight hand to hand, named in <c>interim</c>.
/// </summary>
public static class CombatChoice
{
    public static CombatMode Choose(CombatProfile combat, CombatRange band, bool usableGun, bool tooClose, int ticksSincePunched,
        out string? interim)
    {
        var behaviour = combat.Behavior(band);
        interim = behaviour is CombatBehavior.BarabasShoot or CombatBehavior.BarabasAdvance or CombatBehavior.BarabasMelee
            or CombatBehavior.SuperNinjaFireball or CombatBehavior.SuperNinjaAdvance or CombatBehavior.SuperNinjaMelee
            or CombatBehavior.MutantMuroMelee or CombatBehavior.MuroThunderbolt
            ? behaviour.ToString() : null;
        // BarabasMelee: hand to hand with his cannon in hand too, until D5 builds his fight (as before 5b-4).
        if (behaviour is CombatBehavior.Melee or CombatBehavior.BarabasMelee) return CombatMode.Melee;
        if (!usableGun)
        {
            if (interim is not null || MeleeSwitch.Says(combat, band, ticksSincePunched)) return CombatMode.Melee;
            return CombatMode.NoGun;
        }
        if (tooClose && MeleeSwitch.Says(combat, band, ticksSincePunched)) return CombatMode.Melee;
        return behaviour switch
        {
            CombatBehavior.FiringCharge => CombatMode.Charge,
            CombatBehavior.Stare or CombatBehavior.None => CombatMode.Stare,
            CombatBehavior.RunForAlarm => CombatMode.RunForAlarm,
            _ => CombatMode.Shoot,
        };
    }
}
