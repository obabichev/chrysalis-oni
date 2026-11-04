using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// The impact tables of level0 joined for lookups (particles.md §7): the effect table, the impact and material parent
/// chains (names without the Impt/Mtrl prefixes; null = root) and the level-texture → material table.
/// </summary>
public sealed class ImpactData
{
    public const string DefaultMaterial = "Default";

    /// <summary>The materials a blow meets at a force or boss shield and at a super shield (Mtrl; Super_Shield → Shield → Character).</summary>
    public const string ShieldMaterial = "Shield", SuperShieldMaterial = "Super_Shield";

    private const int MaxChain = 32;

    public ImpactData(ImpactEffectTable table, IReadOnlyDictionary<string, string?> impactParents,
        IReadOnlyDictionary<string, string?> materialParents, IReadOnlyDictionary<string, string> textureMaterials)
    {
        Table = table;
        ImpactParents = impactParents;
        MaterialParents = materialParents;
        TextureMaterials = textureMaterials;
    }

    public static readonly ImpactData Empty = new(
        new ImpactEffectTable(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<ImpactEffect>()),
        new Dictionary<string, string?>(), new Dictionary<string, string?>(), new Dictionary<string, string>());

    /// <summary>The game settings' health colour ramp (hud.md §1.1), which tints hit flashes too (R-HealthFlash).</summary>
    public HealthSettings Health { get; init; } = HealthSettings.Default;

    public ImpactEffectTable Table { get; }
    public IReadOnlyDictionary<string, string?> ImpactParents { get; }
    public IReadOnlyDictionary<string, string?> MaterialParents { get; }
    public IReadOnlyDictionary<string, string> TextureMaterials { get; }

    /// <summary>The material of a level texture (name without the TXMP prefix, exact case); unlisted or none → Default.</summary>
    public string MaterialOf(string? texture) =>
        texture is not null && TextureMaterials.TryGetValue(texture, out var material) ? material : DefaultMaterial;

    /// <summary>
    /// R-Impact: the particles an ImpactEffect action spawns for (impact type, hit material, modifier). Each component
    /// (Impact, Damage, Projectile) is looked up on its own: walk the impact chain from <paramref name="impact"/> and,
    /// for each impact, the material chain from <paramref name="material"/>; the first pair that has an entry of that
    /// component with modifier Any or <paramref name="modifier"/> gives the particles of all such entries (table
    /// order). Components come in enum order. A pair whose entries carry no particle (a sound only) still ends the
    /// walk: w1_tap on Metal finds its sound-only Impact entry on Metal and its bullet hole and flash on Solid.
    /// </summary>
    public IReadOnlyList<ImpactEffectParticle> Particles(string impact, string material, ImpactModifier modifier)
    {
        var impacts = Chain(impact, ImpactParents);
        var materials = Chain(material, MaterialParents);
        var result = new List<ImpactEffectParticle>();
        foreach (var component in Enum.GetValues<ImpactComponent>())
        {
            bool found = false;
            foreach (var i in impacts)
            {
                foreach (var m in materials)
                {
                    foreach (var e in Table.Effects)
                    {
                        if (e.Component != component || Table.Impacts[e.Impact] != i || Table.Materials[e.Material] != m) continue;
                        if (e.Modifier != ImpactModifier.Any && e.Modifier != modifier) continue;
                        found = true;
                        result.AddRange(e.Particles);
                    }
                    if (found) break;
                }
                if (found) break;
            }
        }
        return result;
    }

    /// <summary>
    /// The sounds an impact plays (footsteps, landings, shots on walls; sound.md §7): per component, the same walk as
    /// <see cref="Particles"/>; the first (impact, material) pair with an entry of that component for the modifier
    /// gives the sound of its entry with exactly <paramref name="modifier"/>, else of its Any entry (none when that
    /// entry has no sound). Components come in enum order.
    /// </summary>
    public IReadOnlyList<string> Sounds(string impact, string material, ImpactModifier modifier) =>
        SoundEntries(impact, material, modifier).Select(e => e.Sound).OfType<string>().Where(s => s.Length > 0).ToList();

    /// <summary>
    /// The AI noises an impact makes (ai.md §2.2: footsteps, landings, melee hits, projectile impacts): the entries
    /// <see cref="Sounds"/> picks, those whose sound record the AI can hear, in component order.
    /// </summary>
    public IReadOnlyList<AiSoundSpec> AiSounds(string impact, string material, ImpactModifier modifier) =>
        SoundEntries(impact, material, modifier).Select(e => e.AiSound).OfType<AiSoundSpec>().ToList();

    /// <summary>Per component, the entry of the first (impact, material) pair: exactly <paramref name="modifier"/>, else Any.</summary>
    private IEnumerable<ImpactEffect> SoundEntries(string impact, string material, ImpactModifier modifier)
    {
        var impacts = Chain(impact, ImpactParents);
        var materials = Chain(material, MaterialParents);
        foreach (var component in Enum.GetValues<ImpactComponent>())
        {
            ImpactEffect? exact = null, any = null;
            foreach (var i in impacts)
            {
                foreach (var m in materials)
                {
                    foreach (var e in Table.Effects)
                    {
                        if (e.Component != component || Table.Impacts[e.Impact] != i || Table.Materials[e.Material] != m) continue;
                        if (e.Modifier == modifier) exact ??= e;
                        else if (e.Modifier == ImpactModifier.Any) any ??= e;
                    }
                    if (exact is not null || any is not null) break;
                }
                if (exact is not null || any is not null) break;
            }
            if ((exact ?? any) is { } entry) yield return entry;
        }
    }

    private static List<string> Chain(string start, IReadOnlyDictionary<string, string?> parents)
    {
        var chain = new List<string>();
        for (string? n = start; n is not null && chain.Count < MaxChain && !chain.Contains(n); n = parents.GetValueOrDefault(n))
            chain.Add(n);
        return chain;
    }
}

public static class ImpactDataLoader
{
    public const string EffectsName = "BINAEINOimpact_effects", TextureMaterialsName = "BINADBMTTextureMaterials";

    /// <summary>Reads the 94 Impt, 30 Mtrl, the EINO table and the DBMT table of level0. Any missing table is a format error.</summary>
    public static ImpactData Load(InstanceFile level0)
    {
        var files = new LevelFiles(level0, level0);
        IReadOnlyDictionary<string, string?> Parents(Tag tag, Func<InstanceRef, int> readParent)
        {
            var result = new Dictionary<string, string?>(StringComparer.Ordinal);
            string prefix = tag.ToString();
            foreach (var d in level0.Instances.Where(d => d.Tag == tag && !d.IsPlaceholder && d.Name is not null))
            {
                var instance = new InstanceRef(level0, d.Index);
                string? parent = files.LinkedDescriptor(instance, readParent(instance))?.Name;
                result[d.Name![prefix.Length..]] = parent?[prefix.Length..];
            }
            return result;
        }

        byte[] Data(string name) => level0.TryFind(name, out int index)
            ? Bina.ReadData(new InstanceRef(level0, index))
            : throw new OniFormatException(level0.FileName, $"{name} is missing");

        return new ImpactData(
            Onie.Read(Data(EffectsName), $"{level0.FileName} {EffectsName}"),
            Parents(Impt.Id, Impt.ReadParent), Parents(Mtrl.Id, Mtrl.ReadParent),
            Tmbd.Read(Data(TextureMaterialsName), $"{level0.FileName} {TextureMaterialsName}"))
        {
            Health = level0.TryFind(GameSettingsSounds.InstanceName, out _) ? GameSettingsHealth.Read(level0) : HealthSettings.Default,
        };
    }
}
