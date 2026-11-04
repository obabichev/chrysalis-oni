using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;
using OniNextgen.Simulation.Presentation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The mode each particle class is drawn with (particles.md R-Blend), both sets, level0 and every level file.</summary>
public class ParticleBlendRealDataTests(ITestOutputHelper output)
{
    private static readonly string[] AlphaClasses =
    {
        "env_smoke1_p01", "env_steam_p01", "env_fog_p01", "env_rain_p01", "env_snow_p01", "steam2_p", "shower1_p", "impact1_p",
        "h2h_dust_p01", "w1_tap_f01", "w1_tap_p07", "w2_sap_p08", "w5_sbg_p02", "w9_scr_p09", "glass_shard", "hitfle_p02",
    };

    /// <summary>Classes drawing a texture with AdditiveBlend: flashes, fire and glows.</summary>
    private static readonly string[] AdditiveTextures = { "fireball", "fire5", "hit", "w1_flash1", "cumulous", "debris" };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_sprite_class_gets_the_mode_of_its_texture()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var classes = new Dictionary<string, ParticleClassRecord>(ParticleCatalog.Load(data.Globals));
            foreach (int n in data.LevelNumbers)
            {
                using var files = data.OpenLevel(n);
                foreach (var (k, v) in ParticleCatalog.Load(files.Level)) classes.TryAdd(k, v);
            }
            var flags = TextureFlagsOf(data, classes.Values.Select(c => c.TexGeom).Where(t => t.Length > 0).ToHashSet());
            var drawn = classes.Values.Where(c => c.TexGeom.Length > 0
                && c.DisplayType is not (ParticleDisplayType.Decal or ParticleDisplayType.Vector or ParticleDisplayType.Geometry)).ToList();

            // notfoundtex, an opaque near-white placeholder, belongs to emitter-only classes (Invisible, never drawn) but for
            // three small quads that do draw it, as near-white as they were when additive.
            var placeholders = drawn.Where(c => c.TexGeom == "notfoundtex").ToList();
            Assert.Equal(new[] { "env_elec_p05", "env_peak_e01", "w7a_scc_p05" },
                placeholders.Where(c => (c.Flags2 & ParticleFlags2.Invisible) == 0).Select(c => c.Name).Order(StringComparer.Ordinal));

            var seen = drawn.Where(c => c.TexGeom != "notfoundtex" && flags.ContainsKey(c.TexGeom)).ToList();
            int alpha = seen.Count(c => ParticleBlend.Of(flags[c.TexGeom]) == ParticleBlendMode.Alpha);
            int additive = seen.Count - alpha;
            output.WriteLine($"{set}: {drawn.Count} sprite classes: {additive} additive, {alpha} alpha, {placeholders.Count} placeholders, " +
                $"{drawn.Count - seen.Count - placeholders.Count} without a texture");
            Assert.Equal(462, additive);
            Assert.Equal(144, alpha);
            Assert.Equal(134, placeholders.Count);
            Assert.Equal(95, drawn.Count - seen.Count - placeholders.Count);

            foreach (string name in AlphaClasses)
                Assert.True(ParticleBlend.Of(flags[classes[name].TexGeom]) == ParticleBlendMode.Alpha, $"{set} {name}");
            foreach (string texture in AdditiveTextures)
                Assert.True(ParticleBlend.Of(flags[texture]) == ParticleBlendMode.Additive, $"{set} {texture}");
        }
    }

    /// <summary>Each name's TXMP flags, from level0 first, then the level files (in vanilla some art lives only there).</summary>
    private static Dictionary<string, TextureFlags> TextureFlagsOf(GameData data, HashSet<string> names)
    {
        var flags = new Dictionary<string, TextureFlags>(StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (data.Globals.TryFind(Txmp.Id + name, out int i) && !data.Globals.Instances[i].IsPlaceholder)
                flags[name] = Txmp.Read(new InstanceRef(data.Globals, i)).Flags;
        }
        foreach (int n in data.LevelNumbers)
        {
            using var files = data.OpenFiles(n);
            foreach (string name in names)
            {
                if (flags.ContainsKey(name) || !files.Level.TryFind(Txmp.Id + name, out int i)) continue;
                if (files.ResolvePlaceholder(new InstanceRef(files.Level, i)) is { } local) flags[name] = Txmp.Read(local).Flags;
            }
        }
        return flags;
    }
}
