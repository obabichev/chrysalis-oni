using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// A weapon class ready to use (docs/formats/weapons.md §1): the ONWC record with its mesh and HUD/glow textures
/// decoded. Any of them may be null (no link, unresolved, or undecodable in lenient mode).
/// </summary>
public sealed class WeaponClass
{
    public required OnwcRecord Data { get; init; }

    /// <summary>The class name, e.g. w1_tap (the ONWC name field, which equals the instance name without prefix).</summary>
    public string Name => Data.Name;

    /// <summary>TwoHanded weapons are rifles (RightRifle/LeftRifle varient); all others are pistols.</summary>
    public bool IsRifle => (Data.Flags & WeaponFlags.TwoHanded) != 0;

    /// <summary>Reloads with energy cells; otherwise with ballistic clips.</summary>
    public bool UsesCells => (Data.Flags & WeaponFlags.UsesCells) != 0;

    public PartMesh? Mesh { get; init; }

    /// <summary>The M3GM's own texture.</summary>
    public Texture? MeshTexture { get; init; }

    public Texture? Crosshair { get; init; }
    public Texture? CrosshairLocked { get; init; }
    public Texture? AmmoIcon { get; init; }
    public Texture? AmmoEmpty { get; init; }
    public Texture? AmmoFill { get; init; }

    /// <summary>Floor glow under a dropped weapon: empty / loaded.</summary>
    public Texture? Glow { get; init; }
    public Texture? GlowAmmo { get; init; }

    public IReadOnlyList<LoadIssue> Issues { get; init; } = Array.Empty<LoadIssue>();
}

public static class WeaponCatalog
{
    public const string ClassPrefix = "ONWC";

    /// <summary>
    /// Every ONWC of level0 by name (w1_tap … w12_ba2). A bad record is always a format error; an undecodable mesh or
    /// texture is an issue of its class in lenient mode and an error in strict mode.
    /// </summary>
    public static IReadOnlyDictionary<string, WeaponClass> Load(GameData data, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        using var files = data.OpenFiles(0);
        var textures = new Dictionary<InstanceRef, Texture>();
        var result = new Dictionary<string, WeaponClass>(StringComparer.Ordinal);
        foreach (var d in files.Level.Instances.Where(d => d.Tag == Onwc.Id && !d.IsPlaceholder))
        {
            var instance = new InstanceRef(files.Level, d.Index);
            var record = Onwc.Read(instance);
            var issues = new List<LoadIssue>();
            PartMesh? mesh = null;
            Texture? meshTexture = null;
            if (files.Resolve(instance, record.Geometry) is { } geometry)
            {
                try
                {
                    mesh = PartMeshLoader.Load(files, geometry);
                    meshTexture = Texture(geometry, M3gm.Read(geometry).Texture);
                }
                catch (OniFormatException ex) when (!options.Strict)
                {
                    issues.Add(new LoadIssue(ex.Message));
                }
            }
            result[record.Name] = new WeaponClass
            {
                Data = record,
                Mesh = mesh,
                MeshTexture = meshTexture,
                Crosshair = Texture(instance, record.Normal.Texture),
                CrosshairLocked = Texture(instance, record.Locked.Texture),
                AmmoIcon = Texture(instance, record.AmmoIcon),
                AmmoEmpty = Texture(instance, record.AmmoEmpty),
                AmmoFill = Texture(instance, record.AmmoFill),
                Glow = Texture(instance, record.Glow),
                GlowAmmo = Texture(instance, record.GlowAmmo),
                Issues = issues,
            };

            Texture? Texture(InstanceRef from, int link)
            {
                if (files.Resolve(from, link) is not { } txmp) return null;
                try
                {
                    if (!textures.TryGetValue(txmp, out var texture)) textures[txmp] = texture = TextureLoader.Load(txmp);
                    return texture;
                }
                catch (OniFormatException ex) when (!options.Strict)
                {
                    issues.Add(new LoadIssue(ex.Message));
                    return null;
                }
            }
        }
        return result;
    }
}
