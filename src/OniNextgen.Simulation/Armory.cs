using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A data set's weapons (docs/formats/weapons.md §1): the 12 weapon classes of level0, the particle classes their slots
/// reach (compiled once, particles.md §9) and the impact tables, loaded once per data set; it makes weapons by name.
/// </summary>
public sealed class Armory
{
    public static readonly Armory Empty = new(new Dictionary<string, WeaponClass>(), ParticleLibrary.Empty);

    public Armory(IReadOnlyDictionary<string, WeaponClass> weapons, ParticleLibrary particles)
    {
        Weapons = weapons;
        Particles = particles;
    }

    public IReadOnlyDictionary<string, WeaponClass> Weapons { get; }

    /// <summary>The particle classes the weapons reach, with the impact tables.</summary>
    public ParticleLibrary Particles { get; }

    /// <summary>
    /// How each power-up kind looks lying in a level (game settings, weapons.md §5.1); empty when unread.
    /// </summary>
    public IReadOnlyList<PowerUpLook> PowerUps { get; init; } = Array.Empty<PowerUpLook>();

    public ImpactData Impacts => Particles.Impacts;

    /// <summary>
    /// Loads the weapon classes, the particle classes and the impact tables of level0. Missing particle classes are
    /// warnings of the library (R-MissingClass); an unimplemented action in a reached class throws (spec §7.6).
    /// </summary>
    public static Armory Load(GameData data, LoadOptions? options = null)
    {
        var weapons = WeaponCatalog.Load(data, options);
        var roots = weapons.Values.SelectMany(w => w.Data.Slots).Select(s => s.ClassName).Distinct(StringComparer.Ordinal).ToList();
        var particles = ParticleLibrary.Load(ParticleCatalog.Load(data.Globals), roots, ImpactDataLoader.Load(data.Globals));
        IReadOnlyList<PowerUpLook> looks;
        try
        {
            looks = GameSettingsPowerUps.Read(data.Globals);
        }
        catch (OniFormatException)
        {
            looks = Array.Empty<PowerUpLook>();   // the items then show their placeholder boxes
        }
        return new Armory(weapons, particles) { PowerUps = looks };
    }

    public WeaponClass? Find(string name) => Weapons.GetValueOrDefault(name);

    /// <summary>
    /// The weapons a character can really use (milestone 4b spec §7.1): every class but w10_sni (never used) and w12_ba2
    /// (the Wave Motion Cannon's beam), in weapon number order (w11_ba1 last).
    /// </summary>
    public IReadOnlyList<string> RealWeapons => Weapons.Keys
        .Where(n => n is not ("w10_sni" or "w12_ba2"))
        .OrderBy(Number).ThenBy(n => n, StringComparer.Ordinal)
        .ToList();

    /// <summary>The weapon number of a class name (w11_ba1 → 11; int.MaxValue when it has none).</summary>
    public static int Number(string name) =>
        name.Length > 1 && int.TryParse(name.AsSpan(1, Math.Max(name.IndexOf('_') - 1, 0)), out int number) ? number : int.MaxValue;

    /// <summary>
    /// A placed character's starting weapon and inventory (weapons.md §5.1, R-Magazine, R-Inventory, R-SpawnState): the
    /// CHAR's weapon at its ammo percentage (InfiniteAmmo kept), drawn; its spare clips, cells and hypos, capped at
    /// <see cref="Inventory.Cap"/> for the player and uncapped for the others; its shields, cloaks and the LSI. An
    /// unarmed placement or an unknown weapon name gives no weapon.
    /// </summary>
    public void Equip(Fighter fighter, CharacterPlacement placement, bool player)
    {
        var inventory = fighter.Inventory;
        inventory.Uncapped = !player;
        inventory.Clips = player ? Math.Min(placement.SpareClips, Inventory.Cap) : placement.SpareClips;
        inventory.Cells = player ? Math.Min(placement.SpareCells, Inventory.Cap) : placement.SpareCells;
        inventory.Hypos = player ? Math.Min(placement.SpareHypos, Inventory.Cap) : placement.SpareHypos;
        if (placement.Shield > 0) inventory.Give(PowerUpKind.Shield, placement.Shield);
        if (placement.Cloak > 0) inventory.Give(PowerUpKind.Invisibility, placement.Cloak);
        inventory.Lsi = placement.HasLsi;
        if (!placement.HasWeapon || Find(placement.Weapon) is null) return;
        fighter.Arm(Create(placement.Weapon, placement.AmmoPercentage, placement.InfiniteAmmo));
    }

    /// <summary>
    /// A new weapon of the class <paramref name="name"/>: full (a placed or spawned weapon, R-PlacedAmmo), or a
    /// character's at its ammo percentage (R-Magazine).
    /// </summary>
    /// <exception cref="ArgumentException">No weapon class of that name.</exception>
    public Weapon Create(string name, uint ammoPercentage = 100, bool infiniteAmmo = false)
    {
        var weaponClass = Find(name) ?? throw new ArgumentException($"no weapon class '{name}'", nameof(name));
        return new Weapon(weaponClass, Weapon.StartingMagazine(weaponClass.Data, ammoPercentage), infiniteAmmo);
    }
}
