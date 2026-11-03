using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The CMBT range bands (ai.md §4.1; ruling "Bands"): short below the profile's short range, medium below its medium
/// range, else long; moving outwards from a nearer band gives the retreat variants (short → medium: MediumRetreat;
/// short, medium or MediumRetreat → long: LongRetreat), which last while the band does not change and end when the
/// target comes nearer. Re-evaluated every <see cref="AiBrain.CombatCheckPeriod"/> ticks by the body [L].
/// </summary>
public static class CombatBands
{
    public static CombatRange Plain(CombatProfile combat, float distance) =>
        distance < combat.ShortRange ? CombatRange.ShortRange
        : distance < combat.MediumRange ? CombatRange.MediumRange : CombatRange.LongRange;

    public static CombatRange Next(CombatProfile combat, float distance, CombatRange? previous)
    {
        var plain = Plain(combat, distance);
        return (plain, previous) switch
        {
            (CombatRange.MediumRange, CombatRange.ShortRange or CombatRange.MediumRetreat) => CombatRange.MediumRetreat,
            (CombatRange.LongRange, CombatRange.ShortRange or CombatRange.MediumRange or CombatRange.MediumRetreat
                or CombatRange.LongRetreat) => CombatRange.LongRetreat,
            _ => plain,
        };
    }
}
