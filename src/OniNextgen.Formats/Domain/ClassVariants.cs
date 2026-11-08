using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// Which classes a level can put in a placement's place (characters.md "ONCV", ai.md §1.3): every class of the level
/// file and level0 by its variant (ONCC 0x434), and each variant's Hard upgrade (ONCV 0x2C). A RandomCostume placement
/// becomes any class of its class's variant; an UpgradeDifficulty placement on Hard any class of the upgrade's variant.
/// Variant names are the ONCV instance names without the prefix, case ignored; class names are as placed (no prefix).
/// </summary>
public sealed class ClassVariants
{
    private readonly Dictionary<string, string> _variantOf;
    private readonly Dictionary<string, List<string>> _classes;
    private readonly Dictionary<string, string> _upgrade;

    private ClassVariants(Dictionary<string, string> variantOf, Dictionary<string, List<string>> classes, Dictionary<string, string> upgrade)
    {
        _variantOf = variantOf;
        _classes = classes;
        _upgrade = upgrade;
    }

    public static readonly ClassVariants Empty = new(new(StringComparer.Ordinal), new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));

    /// <summary>The variant of a class (null: no such class, or it has no variant).</summary>
    public string? VariantOf(string className) => _variantOf.GetValueOrDefault(className);

    /// <summary>The classes of a variant: the level file's in file order, then level0's (a name the level file has is the level file's).</summary>
    public IReadOnlyList<string> ClassesOf(string variant) => _classes.TryGetValue(variant, out var list) ? list : Array.Empty<string>();

    /// <summary>The variant a variant's classes become on Hard (null: none, or its upgrade names no variant).</summary>
    public string? UpgradeOf(string variant) => _upgrade.GetValueOrDefault(variant);

    /// <summary>
    /// The variant a placement draws its class from and whether it draws at all: on Hard (<paramref name="hard"/>) an
    /// UpgradeDifficulty placement whose variant has an upgrade with classes draws from the upgrade's; a RandomCostume
    /// placement draws from its own variant. Null: it keeps its placed class.
    /// </summary>
    public string? DrawFrom(CharacterPlacement placement, bool hard)
    {
        if (VariantOf(placement.ClassName) is not { } variant) return null;
        if (hard && (placement.Flags & CharacterFlags.UpgradeDifficulty) != 0 && UpgradeOf(variant) is { } up && ClassesOf(up).Count > 0)
            return up;
        return (placement.Flags & CharacterFlags.RandomCostume) != 0 && ClassesOf(variant).Count > 0 ? variant : null;
    }

    /// <summary>Every class a placement could become on any difficulty (its own first), so a level loads them all up front.</summary>
    public IEnumerable<string> Candidates(CharacterPlacement placement)
    {
        yield return placement.ClassName;
        foreach (bool hard in new[] { false, true })
            if (DrawFrom(placement, hard) is { } variant)
                foreach (var c in ClassesOf(variant)) yield return c;
    }

    /// <summary>Reads every ONCV and every ONCC's variant link of the level file and level0.</summary>
    public static ClassVariants Load(LevelFiles files)
    {
        var variantOf = new Dictionary<string, string>(StringComparer.Ordinal);
        var classes = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var oncc = Tag.Parse("ONCC");
        foreach (var file in ReferenceEquals(files.Level, files.Globals) ? new[] { files.Level } : new[] { files.Level, files.Globals })
        {
            var local = new LevelFiles(file, file);
            foreach (var d in file.Instances)
            {
                if (d.Tag != oncc || d.IsPlaceholder || d.Name is not { Length: > 4 } name) continue;
                string className = CharacterLoader.ClassName(name);
                if (variantOf.ContainsKey(className)) continue;   // the level file's class hides level0's
                var instance = new InstanceRef(file, d.Index);
                var r = new InstanceReader(instance, oncc);
                if (r.Size < Oncc.MinSize) continue;
                // The link is file-local; a placeholder still carries the variant's name.
                if (local.LinkedDescriptor(instance, r.ReadInt32(0x434))?.Name is not { Length: > 4 } variant) continue;
                variantOf[className] = variant[4..];
                if (!classes.TryGetValue(variant[4..], out var list)) classes[variant[4..]] = list = new List<string>();
                list.Add(className);
            }
        }
        var variants = new List<CharacterVariant>();
        foreach (var file in ReferenceEquals(files.Level, files.Globals) ? new[] { files.Level } : new[] { files.Level, files.Globals })
        {
            try
            {
                variants.AddRange(CharacterVariants.Read(file));
            }
            catch (OniFormatException)
            {
                // A malformed variant costs that file's upgrades, never the level (lenient, like the other cosmetic parts).
            }
        }
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in variants)
        {
            byName.TryAdd(v.VariantName, v.Name);
            byName.TryAdd(v.Name, v.Name);
        }
        var upgrade = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in variants)
            if (v.UpgradeName.Length > 0 && byName.TryGetValue(v.UpgradeName, out var up)) upgrade.TryAdd(v.Name, up);
        return new ClassVariants(variantOf, classes, upgrade);
    }
}
