using System.Buffers.Binary;
using System.Globalization;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Impt, Mtrl, EINO and DBMT of level0 against OniSplit's XML and the survey (particles.md §1.6, §7).</summary>
public class OniSplitImpactTests
{
    /// <summary>The impact types the weapons' particle classes name (particles.md §7).</summary>
    private static readonly string[] WeaponImpacts =
        { "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc", "w8_mbo", "w10_sni", "w11_ba1", "w12_ba2", "Weapon_Bounce" };

    private static IEnumerable<(string Set, InstanceFile Level0, ImpactData Data)> Sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, data.Globals, ImpactDataLoader.Load(data.Globals));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Counts_are_94_30_84_288_361_223()
    {
        foreach (var (_, level0, data) in Sets())
        {
            Assert.True(level0.TryFind(ImpactDataLoader.EffectsName, out int index));
            var raw = Bina.ReadData(new InstanceRef(level0, index));
            var counts = Enumerable.Range(0, 6).Select(i => BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(0x0C + 4 * i)));
            Assert.Equal(new[] { 94, 30, 84, 288, 361, 223 }, counts);
            Assert.Equal((94, 30, 361), (data.Table.Impacts.Count, data.Table.Materials.Count, data.Table.Effects.Count));
            Assert.Equal((94, 30), (data.ImpactParents.Count, data.MaterialParents.Count));
            Assert.Equal(84, data.Table.Effects.Sum(e => e.Particles.Count));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Dbmt_has_1637_entries()
    {
        foreach (var (_, _, data) in Sets())
        {
            Assert.Equal(1637, data.TextureMaterials.Count);
            Assert.Equal("Heavy_Metal", data.MaterialOf("HQ_BELT"));
            Assert.Equal("Cloth", data.MaterialOf("covcrate_4"));
            Assert.Equal("Soft", data.MaterialOf("COVCRATE_4"));
            Assert.All(data.TextureMaterials.Values, m => Assert.Contains(m, data.Table.Materials));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Tables_match_OniSplit_xml()
    {
        foreach (var (set, _, data) in Sets())
        {
            string folder = Path.Combine(RealData.Reference!, set, "level0_Final", "xml");

            // EINO: OniSplit groups the effects by impact, then by material, both in table order.
            var t = data.Table;
            XElement Particle(ImpactEffectParticle p) => new("Particle", new XElement("Name", p.ClassName),
                new XElement("Orientation", p.Orientation), new XElement("Location", p.Location),
                p.Location == 1 ? new XElement("Offset", OniSplitXml.Text(p.Offset)) : null,
                p.Location == 4 ? new XElement("Decal1", p.Decal1 ? "true" : "false") : null,
                p.Location == 4 ? new XElement("Decal2", p.Decal2 ? "true" : "false") : null);
            XElement Effect(ImpactEffect e) => new("ImpactEffect", new XElement("Component", e.Component),
                new XElement("Modifier", e.Modifier), new XElement("Sound", e.Sound), new XElement("Particles", e.Particles.Select(Particle)));
            XElement Impact(string impact, int i) => new("Impact", new XAttribute("Name", impact),
                t.Materials.Select((material, m) => (Name: material, Effects: t.Effects.Where(e => e.Impact == i && e.Material == m).ToList()))
                    .Where(x => x.Effects.Count > 0)
                    .Select(x => new XElement("Material", new XAttribute("Name", x.Name), x.Effects.Select(Effect))));
            var ours = new XElement("ImpactEffects", t.Impacts.Select(Impact));
            var theirs = OniSplitXml.Root(OniSplitXml.FileFor(folder, ImpactDataLoader.EffectsName));
            foreach (var sound in theirs.Descendants("Sound").ToList()) sound.ReplaceNodes(sound.Element("Name")?.Value ?? "");
            Assert.Equal(Canonical(theirs), Canonical(ours));

            // DBMT: material → textures.
            var pairs = data.TextureMaterials.Select(p => $"{p.Value}/{p.Key}").OrderBy(s => s, StringComparer.Ordinal);
            var xmlPairs = OniSplitXml.Root(OniSplitXml.FileFor(folder, ImpactDataLoader.TextureMaterialsName)).Elements("Material")
                .SelectMany(m => m.Elements("Texture").Select(x => $"{m.Attribute("Name")!.Value}/{x.Value}"))
                .OrderBy(s => s, StringComparer.Ordinal);
            Assert.Equal(xmlPairs, pairs);

            // Parents.
            foreach (var (prefix, parents, element) in new[] { ("Impt", data.ImpactParents, "ParentImpact"), ("Mtrl", data.MaterialParents, "ParentMaterial") })
                foreach (var (name, parent) in parents)
                {
                    string xml = OniSplitXml.Root(OniSplitXml.FileFor(folder, prefix + name)).Element(element)!.Value.Trim();
                    Assert.Equal(xml, parent is null ? "" : prefix + parent);
                }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W1_tap_light_on_metal_spawns_the_pistol_wall_flash()
    {
        foreach (var (_, _, data) in Sets())
        {
            // Metal → Hard → Solid: the Impact entry on Metal is a sound only; the Damage entry on Solid has the
            // bullet hole and w1_tap_x01, which emits the w1_tap_f01/f02 flashes.
            Assert.Equal(new[] { "d__BULLETHOLE", "w1_tap_x01" },
                data.Particles("w1_tap", "Metal", ImpactModifier.Light).Select(p => p.ClassName));
            Assert.Equal(new[] { "hitarm_e01" }, data.Particles("w1_tap", "Armor", ImpactModifier.Light).Select(p => p.ClassName));
            Assert.Equal(new[] { "hitfle_e01" }, data.Particles("w1_tap", "Cloth", ImpactModifier.Light).Select(p => p.ClassName));
        }
    }

    /// <summary>Walking ParentImpact adds no class to any weapon impact (survey §7 measurement, under our R-Impact).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Impact_parent_fallback_adds_no_class_for_weapon_impacts()
    {
        foreach (var (set, _, data) in Sets())
        {
            var orphaned = new ImpactData(data.Table, data.Table.Impacts.ToDictionary(i => i, _ => (string?)null),
                data.MaterialParents, data.TextureMaterials);
            int lookups = 0;
            foreach (var impact in WeaponImpacts)
                foreach (var material in data.Table.Materials)
                    foreach (var modifier in Enum.GetValues<ImpactModifier>())
                    {
                        var full = data.Particles(impact, material, modifier).Select(p => p.ClassName).ToHashSet();
                        var own = orphaned.Particles(impact, material, modifier).Select(p => p.ClassName).ToHashSet();
                        Assert.True(full.IsSubsetOf(own), $"{set} {impact} on {material} {modifier}: parents add {string.Join(",", full.Except(own))}");
                        lookups++;
                    }
            Assert.Equal(12 * 30 * 4, lookups);
        }
    }

    /// <summary>The element tree as text, numbers normalised to float32.</summary>
    private static string Canonical(XElement e)
    {
        string Norm(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? OniSplitXml.Text(f) : s;
        var attributes = string.Join(" ", e.Attributes().Select(a => $"{a.Name}={a.Value}"));
        return e.HasElements
            ? $"<{e.Name} {attributes}>{string.Concat(e.Elements().Select(Canonical))}</{e.Name}>"
            : $"<{e.Name} {attributes}>{Norm(e.Value.Trim())}</{e.Name}>";
    }
}
