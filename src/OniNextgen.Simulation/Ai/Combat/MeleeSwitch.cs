using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The CMBT melee switch (ai.md §4.1 "Melee switch", ruling "Melee switch"), asked by <see cref="CombatChoice"/> as the
/// original asks it (5b-4): of an armed AI only when it stands too close to shoot, of one without a usable gun before
/// its no-gun chain. Its constants are the combat body's: the IfPunched window and the distance beyond which a melee AI
/// closes in by a route.
/// </summary>
public static class MeleeSwitch
{
    /// <summary>IfPunched: a melee hit by the target this recently (ticks) switches to melee (the original's 240 [L]).</summary>
    public const int PunchedTicks = 240;

    /// <summary>Beyond this distance (units), or without a clear line, a melee AI closes in by a route, not by its techniques.</summary>
    public const float RouteBeyond = 40f;

    /// <summary>
    /// The CMBT melee switch alone (ai.md §4.1): AlwaysMelee; IfPunched: the target hit it in melee within
    /// <see cref="PunchedTicks"/>; ShortRange: in the short band; MediumRange: in the short or medium band (their retreat
    /// variants included); never for None and the unused IfAttackOpportunity [L].
    /// </summary>
    public static bool Says(CombatProfile combat, CombatRange band, int ticksSincePunched) => combat.MeleeOverride switch
    {
        MeleeOverride.AlwaysMelee => true,
        MeleeOverride.IfPunched => ticksSincePunched < PunchedTicks,
        MeleeOverride.ShortRange => band == CombatRange.ShortRange,
        MeleeOverride.MediumRange => band is CombatRange.ShortRange or CombatRange.MediumRange or CombatRange.MediumRetreat,
        _ => false,
    };

    /// <summary>A drawn gun with ammunition, one it can reload, or one it is reloading.</summary>
    public static bool UsableGun(Fighter self) =>
        self is { Armed: true, Weapon: { } weapon } && (!weapon.Empty || self.Reloading || weapon.CanReload(self.Inventory.Spares(weapon.Class.UsesCells)));
}
