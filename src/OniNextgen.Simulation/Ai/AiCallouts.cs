using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// R-Callouts (D11): a class's ten vocalisation lines and their chances (ONCC 0x2B0/0x2BC). A line is said when a roll of
/// 0–99 on the AI's own random numbers is below its chance and the class has a line [L]; the roll is made either way,
/// so the AI's random numbers (and the world's state hash) do not depend on the sounds.
/// </summary>
public sealed class AiCallouts
{
    private readonly OnccVocalisations _table;

    public AiCallouts(OnccVocalisations table) => _table = table;

    /// <summary>The line of <paramref name="v"/> to say now, or null (the roll failed or the class has none).</summary>
    public string? Pick(AiVocalisation v, Random random)
    {
        int roll = random.Next(100);
        string line = _table.Line(v);
        return roll < _table.Chance(v) && line.Length > 0 ? line : null;
    }
}
