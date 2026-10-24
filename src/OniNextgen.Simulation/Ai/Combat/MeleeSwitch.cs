using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// When an AI in combat fights hand to hand (ai.md §4.1 "Melee switch", ruling "Melee switch"; checked every
/// <see cref="AiBrain.CombatCheckPeriod"/> ticks by its body). The range band is the distance's: short below the profile's
/// short range, medium below its medium range, else long. It fights hand to hand when the band's behaviour is Melee
/// (CMBT 14's short band), or when its CMBT melee switch says so — AlwaysMelee; IfPunched: its target hit it in melee
/// within <see cref="PunchedTicks"/>; ShortRange / MediumRange: in that band or nearer; never for None and the unused
/// IfAttackOpportunity [L] —, or when it has no usable gun (none drawn, or empty without a spare to reload): then by
/// its no-gun behaviour, Melee; Retreat and RunForAlarm also fight hand to hand until 5b-4 (<c>interim</c> names
/// them). GoForGunChance and the bands' other behaviours are 5b-4's; an armed AI otherwise keeps shooting.
/// </summary>
public static class MeleeSwitch
{
    /// <summary>IfPunched: a melee hit by the target this recently (ticks) switches to melee (the original's 240 [L]).</summary>
    public const int PunchedTicks = 240;

    /// <summary>Beyond this distance (units), or without a clear line, a melee AI closes in by a route, not by its techniques.</summary>
    public const float RouteBeyond = 40f;

    /// <summary>
    /// Whether <paramref name="self"/> fights <paramref name="target"/> hand to hand now; <paramref name="ticksSincePunched"/>
    /// is the time since its target last hit it in melee. <paramref name="interim"/>: the no-gun behaviour fought as
    /// melee until 5b-4 (<c>"Retreat"</c>, <c>"RunForAlarm"</c>), else null.
    /// </summary>
    public static bool Melee(CombatProfile combat, Fighter self, Fighter target, int ticksSincePunched, out string? interim)
    {
        interim = null;
        float distance = Vector2.Distance(self.Ground, target.Ground);
        var band = distance < combat.ShortRange ? CombatRange.ShortRange
            : distance < combat.MediumRange ? CombatRange.MediumRange : CombatRange.LongRange;
        if (combat.Behavior(band) == CombatBehavior.Melee) return true;
        bool fight = combat.MeleeOverride switch
        {
            MeleeOverride.AlwaysMelee => true,
            MeleeOverride.IfPunched => ticksSincePunched < PunchedTicks,
            MeleeOverride.ShortRange => band == CombatRange.ShortRange,
            MeleeOverride.MediumRange => band is CombatRange.ShortRange or CombatRange.MediumRange,
            _ => false,
        };
        if (fight) return true;
        if (UsableGun(self)) return false;
        if (combat.NoGun != NoGunBehavior.Melee) interim = combat.NoGun.ToString();
        return true;
    }

    /// <summary>A drawn gun with ammunition, or one it can reload.</summary>
    public static bool UsableGun(Fighter self) =>
        self is { Armed: true, Weapon: { } weapon } && (!weapon.Empty || weapon.CanReload(self.Inventory.Spares(weapon.Class.UsesCells)));
}
