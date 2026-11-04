using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>What the combat body does this check (ruling "Behaviours of the bands"; the boss modes: ai.md §4.6).</summary>
public enum CombatMode { Shoot, Charge, Stare, Melee, NoGun, RunForAlarm, BossAdvance, Thunderbolt, Fireball, Teleport }

/// <summary>
/// The combat body's choice every <see cref="AiBrain.CombatCheckPeriod"/> ticks (ai.md §4.1, §4.6): the band's behaviour
/// Melee and the boss melee behaviours fight hand to hand; the super ninja's and Mutant Muro's special behaviours need no
/// gun; with a usable gun, HoldAndFire and BarabasShoot shoot, BarabasAdvance walks in firing, FiringCharge charges, Stare
/// and None stare, RunForAlarm runs for an alarm, and the melee switch is asked only when it stands too close to shoot [L];
/// without one the switch is asked first [L], else its no-gun chain (<see cref="CombatMode.NoGun"/>).
/// </summary>
public static class CombatChoice
{
    public static CombatMode Choose(CombatProfile combat, CombatRange band, bool usableGun, bool tooClose, int ticksSincePunched)
    {
        var behaviour = combat.Behavior(band);
        switch (behaviour)
        {
            case CombatBehavior.Melee or CombatBehavior.BarabasMelee or CombatBehavior.SuperNinjaMelee or CombatBehavior.MutantMuroMelee:
                return CombatMode.Melee;
            case CombatBehavior.MuroThunderbolt:
                return CombatMode.Thunderbolt;
            case CombatBehavior.SuperNinjaFireball:
                return CombatMode.Fireball;
            case CombatBehavior.SuperNinjaAdvance:
                return CombatMode.Teleport;
        }
        if (!usableGun) return MeleeSwitch.Says(combat, band, ticksSincePunched) ? CombatMode.Melee : CombatMode.NoGun;
        if (tooClose && MeleeSwitch.Says(combat, band, ticksSincePunched)) return CombatMode.Melee;
        return behaviour switch
        {
            CombatBehavior.FiringCharge => CombatMode.Charge,
            CombatBehavior.BarabasAdvance => CombatMode.BossAdvance,
            CombatBehavior.Stare or CombatBehavior.None => CombatMode.Stare,
            CombatBehavior.RunForAlarm => CombatMode.RunForAlarm,
            _ => CombatMode.Shoot,
        };
    }
}
