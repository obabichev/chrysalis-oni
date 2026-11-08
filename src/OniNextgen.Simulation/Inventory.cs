using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What a fighter carries besides its weapon (docs/formats/weapons.md §5.3, R-Inventory): spare ballistic clips and
/// energy cells for reloads, hypos, what is left of a force shield and of a phase cloak (R-Shield, R-Cloak: both act from
/// the moment they are taken, nothing is carried for later) and the LSI. Clips, cells and hypos are capped at <see cref="Cap"/> each ("7 hypos, 7 ammo clips, and 7 energy cells")
/// unless <see cref="Uncapped"/> (partners keep their CHAR counts, 1–100).
/// </summary>
public sealed partial class Inventory
{
    public const int Cap = 7;

    /// <summary>A full force shield (the HUD's arc: shield / 100, hud.md §2.2).</summary>
    public const int FullShield = 100;

    /// <summary>A full phase cloak in ticks: the item's page says 30 seconds (the HUD's arc: remaining / 1800, hud.md §2.2).</summary>
    public const int FullCloak = 1800;

    public int Clips { get; set; }
    public int Cells { get; set; }
    public int Hypos { get; set; }

    /// <summary>What is left of her force shield, 0 to <see cref="FullShield"/> (R-Shield); it wears off taking shots.</summary>
    public int Shields { get; set; }

    /// <summary>Ticks left of her phase cloak (R-Cloak): <see cref="FullCloak"/> when taken; a CHAR or a script may give more.</summary>
    public int Cloaks { get; set; }

    /// <summary>Carries the LSI (level 1's <c>chr_has_lsi</c>).</summary>
    public bool Lsi { get; set; }

    /// <summary>No carry limit (placed characters other than the player).</summary>
    public bool Uncapped { get; set; }

    /// <summary>Takes one power-up; false when it is over the cap (the item stays where it is).</summary>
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
            case PowerUpKind.Shield:   // the page: a new shield ends the one before
                Shields = FullShield;
                return true;
            case PowerUpKind.Invisibility:
                Cloaks = FullCloak;
                return true;
            case PowerUpKind.Lsi:
                Lsi = true;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Whether one more power-up of the kind fits (the cap of clips, cells and hypos).</summary>
    public bool CanCarry(PowerUpKind kind) => kind switch
    {
        PowerUpKind.Ammo => Uncapped || Clips < Cap,
        PowerUpKind.EnergyCell => Uncapped || Cells < Cap,
        PowerUpKind.Hypo => Uncapped || Hypos < Cap,
        _ => true,
    };

    /// <summary>
    /// <c>give_powerup</c> (weapons.md §5.3) [L]: <paramref name="amount"/> clips, cells or hypos over any cap; a shield
    /// in percent and a cloak in ticks, where 1 (a CHAR's count, a talk's reward, no amount given) means a full one; the
    /// LSI sets the flag.
    /// </summary>
    public void Give(PowerUpKind kind, int amount)
    {
        switch (kind)
        {
            case PowerUpKind.Ammo: Clips += amount; break;
            case PowerUpKind.EnergyCell: Cells += amount; break;
            case PowerUpKind.Hypo: Hypos += amount; break;
            case PowerUpKind.Shield: Shields = amount == 1 ? FullShield : Math.Clamp(amount, 0, FullShield); break;
            case PowerUpKind.Invisibility: Cloaks = amount == 1 ? FullCloak : Math.Max(amount, 0); break;   // level 13's CHARs: 9999
            case PowerUpKind.Lsi: Lsi = true; break;
        }
    }

    /// <summary><c>chr_inv_reset</c>: no spares, hypos, shields, cloaks or LSI (the weapon goes separately).</summary>
    public void Clear()
    {
        Clips = Cells = Hypos = Shields = Cloaks = 0;
        Lsi = false;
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
