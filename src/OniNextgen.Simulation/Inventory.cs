using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What a fighter carries besides its weapon (docs/formats/weapons.md §5.3, R-Inventory): spare ballistic clips and
/// energy cells for reloads, hypos, force shields and phase cloaks. Clips, cells and hypos are capped at
/// <see cref="Cap"/> each ("7 hypos, 7 ammo clips, and 7 energy cells") unless <see cref="Uncapped"/> (partners keep
/// their CHAR counts, 1–100).
/// </summary>
public sealed class Inventory
{
    public const int Cap = 7;

    public int Clips { get; set; }
    public int Cells { get; set; }
    public int Hypos { get; set; }
    public int Shields { get; set; }
    public int Cloaks { get; set; }

    /// <summary>No carry limit (placed characters other than the player).</summary>
    public bool Uncapped { get; set; }

    /// <summary>Takes one power-up; false when it is over the cap (the item stays where it is) or has no slot (LSI).</summary>
    public bool TryAdd(PowerUpKind kind)
    {
        switch (kind)
        {
            case PowerUpKind.Ammo when Uncapped || Clips < Cap:
                Clips++;
                return true;
            case PowerUpKind.EnergyCell when Uncapped || Cells < Cap:
                Cells++;
                return true;
            case PowerUpKind.Hypo when Uncapped || Hypos < Cap:
                Hypos++;
                return true;
            case PowerUpKind.Shield:
                Shields++;
                return true;
            case PowerUpKind.Invisibility:
                Cloaks++;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Spare cells (<paramref name="cells"/>) or clips.</summary>
    public int Spares(bool cells) => cells ? Cells : Clips;

    /// <summary>Uses one spare cell or clip for a reload; false when there is none.</summary>
    public bool TrySpend(bool cells)
    {
        if (Spares(cells) <= 0) return false;
        if (cells) Cells--;
        else Clips--;
        return true;
    }
}
