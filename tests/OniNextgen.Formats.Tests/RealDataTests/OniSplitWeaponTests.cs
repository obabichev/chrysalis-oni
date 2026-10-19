using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The 12 weapon classes against OniSplit's ONWC XML and the oracles of docs/formats/weapons.md §8.</summary>
public class OniSplitWeaponTests
{
    private static readonly string[] Real = { "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc", "w8_mbo", "w9_scr", "w11_ba1" };

    /// <summary>Every ONWC of level0 of every set with its file, e.g. for link names.</summary>
    private static IEnumerable<(string Set, LevelFiles Files, InstanceRef Instance, OnwcRecord Record)> Weapons()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenFiles(0);
            foreach (var d in files.Level.Instances.Where(d => d.Tag == Onwc.Id && !d.IsPlaceholder))
            {
                var instance = new InstanceRef(files.Level, d.Index);
                yield return (set, files, instance, Onwc.Read(instance));
            }
        }
    }

    private static IEnumerable<(string Set, IReadOnlyDictionary<string, WeaponClass> Catalog)> Catalogs()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, WeaponCatalog.Load(data, new LoadOptions { Strict = true }));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_weapon_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, files, instance, r) in Weapons())
        {
            var x = OniSplitXml.Root(OniSplitXml.FileFor(Path.Combine(RealData.Reference!, set, "level0_Final", "xml"),
                instance.Descriptor.Name!));
            string Link(int link) => files.LinkedDescriptor(instance, link)?.Name ?? "";
            string V(string path) => path.Split('/').Aggregate(x, (e, name) => e.Element(name)!).Value.Trim();
            void Check(string field, string ours, string theirs)
            {
                if (!Same(ours, theirs)) failures.Add($"{set} {r.Name} {field}: ours '{ours}', OniSplit '{theirs}'");
            }

            Check("LaserOrigin", T(r.LaserOrigin), V("LaserSight/Origin"));
            Check("LaserDirection", T(r.LaserDirection),
                $"{V("LaserSight/Stiffness")} {V("LaserSight/AdditionalAzimuth")} {V("LaserSight/AdditionalElevation")}");
            Check("LaserMaxLength", T(r.LaserMaxLength), V("LaserSight/LaserMaxLength"));
            Check("LaserColor", Color(r.LaserColor), V("LaserSight/LaserColor"));
            foreach (var (name, c) in new[] { ("Normal", r.Normal), ("Locked", r.Locked), ("Tunnel", r.Tunnel) })
                Check(name, $"{Link(c.Texture)} | {Color(c.Color)} | {T(c.Scale)}",
                    $"{V($"LaserSight/{name}Texture")} | {V($"LaserSight/{name}Color")} | {V($"LaserSight/{name}Scale")}");
            Check("AmmoMeter", $"{Link(r.AmmoIcon)} {Link(r.AmmoEmpty)} {Link(r.AmmoFill)}",
                $"{V("AmmoMeter/Icon")} {V("AmmoMeter/Empty")} {V("AmmoMeter/Fill")}");
            Check("Geometry", (r.Geometry != 0).ToString(), (V("Geometry").Length > 0).ToString());
            Check("Name", r.Name, V("Name"));
            Check("MouseSensitivity", T(r.MouseSensitivity), V("MouseSensitivity"));
            Check("Recoil", $"{T(r.RecoilBase)} {T(r.RecoilMax)} {T(r.RecoilFactor)} {T(r.RecoilReturnSpeed)} {T(r.RecoilFiringReturnSpeed)}",
                $"{V("Recoil/Base")} {V("Recoil/Max")} {V("Recoil/Factor")} {V("Recoil/ReturnSpeed")} {V("Recoil/FiringReturnSpeed")}");
            Check("Animations", $"{r.RecoilAnimation} {r.ReloadAnimation}", $"{V("RecoilAnimationType")} {V("ReloadAnimationType")}");
            Check("Counts", $"{r.PauseAfterReload} {r.MaxShots} {r.Slots.Count} {r.FiringModes.Count} {r.PauseBeforeReload} {r.ReleaseDelay}",
                $"{V("PauseAfterReload")} {V("MaxShots")} {V("ParticleCount")} {V("FiringModeCount")} {V("PauseBeforeReload")} {V("ReleaseDelay")}");
            Check("Flags", OniSplitXml.Names(r.Flags), V("Flags"));

            var modes = x.Element("FiringModes")!.Elements().ToList();
            for (int i = 0; i < r.FiringModes.Count; i++)
            {
                var m = r.FiringModes[i];
                var e = modes[i];
                string E(string name) => e.Element(name)!.Value.Trim();
                Check($"FiringMode{i}", string.Join(" | ", (m.NoWildShots ? "NoWildShots" : ""), T(m.Direction), T(m.Origin),
                        T(m.PredictionSpeed), T(m.MaxInaccuracyAngle), T(m.AimRadius), T(m.AISoundRadius),
                        T(m.MinShootingDistance), T(m.MaxShootingDistance), I(m.SkillIndex), I((int)m.FightTimer),
                        T(m.ProjectileSpeed), T(m.ProjectileGravity), T(m.SpreadLength), T(m.SpreadWidth), T(m.SpreadSkew)),
                    string.Join(" | ", E("Flags"), E("Direction"), E("Origin"), E("PredictionSpeed"), E("MaxInaccuracyAngle"),
                        E("AimRadius"), E("AISoundRadius"), E("MinShootingDistance"), E("MaxShootingDistance"), E("SkillIndex"),
                        E("FightTimer"), E("ProjectileSpeed"), E("ProjectileGravity"), E("FireSpreadLength"),
                        E("FireSpreadWidth"), E("FireSpreadSkew")));
            }

            var slots = x.Element("Particles")!.Elements().ToList();
            for (int i = 0; i < r.Slots.Count; i++)
            {
                var s = r.Slots[i];
                var t = s.Transform;
                var e = slots[i];
                string E(string name) => e.Element(name)!.Value.Trim();
                Check($"Slot{i}", string.Join(" | ",
                        string.Join(" ", new[] { t.M11, t.M12, t.M13, t.M21, t.M22, t.M23, t.M31, t.M32, t.M33, t.M41, t.M42, t.M43 }.Select(T)),
                        s.ClassName, I(s.UsedAmmo), I(s.ShotDelay), I(s.RoughJusticeShotDelay), I(s.ActiveFrames),
                        I(s.TriggeredBy), I(s.DelayBeforeFiring)),
                    string.Join(" | ", E("Transform"), E("ParticleClass"), E("UsedAmmo"), E("ShotDelay"),
                        E("RoughJusticeShotDelay"), E("ActiveFrames"), E("TriggeredBy"), E("DelayBeforeFiring")));
            }
            if (slots.Skip(r.Slots.Count).Any(e => e.Element("ParticleClass")!.Value.Length > 0))
                failures.Add($"{set} {r.Name}: OniSplit lists a slot beyond ParticleCount");

            Check("Tail", $"{r.EmptyWeaponSound} | {Link(r.Glow)} | {Link(r.GlowAmmo)} | {T(r.GlowTextureScale.X)} {T(r.GlowTextureScale.Y)} | {T(r.PickupHandleOffset)} | {T(r.HoveringHeight)}",
                $"{V("EmptyWeaponSound")} | {V("Glow")} | {V("GlowAmmo")} | {V("GlowTextureScale")} | {V("PickupHandleOffset")} | {V("HoveringHeight")}");
            compared++;
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.Equal(2 * 12, compared);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W1_tap_values()
    {
        foreach (var (_, catalog) in Catalogs())
        {
            var w = catalog["w1_tap"].Data;
            Assert.Equal(10, w.MaxShots);
            Assert.Equal(6, w.Slots.Count);
            Assert.Equal(4, w.ReleaseDelay);
            Assert.Equal((10, 25), ((int)w.PauseBeforeReload, (int)w.PauseAfterReload));
            Assert.Equal(0x0002C030u, (uint)w.Flags);
            Assert.Equal(0.0418879f, w.RecoilBase, 1e-6f);
            Assert.Equal(0.2617994f, w.RecoilMax, 1e-6f);
            Assert.Equal(5f, w.RecoilFactor);
            Assert.Equal(0.00383972f, w.RecoilReturnSpeed, 1e-7f);
            Assert.Equal(0.00174533f, w.RecoilFiringReturnSpeed, 1e-7f);
            var shot = w.Slots[0];
            Assert.Equal(("w1_tap_e01", 1, 12, 4, 0), (shot.ClassName, (int)shot.UsedAmmo, (int)shot.ShotDelay,
                (int)shot.RoughJusticeShotDelay, (int)shot.TriggeredBy));
            Assert.All(w.Slots.Skip(1), s => Assert.Equal(-1, s.TriggeredBy));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W11_ba1_values()
    {
        foreach (var (_, catalog) in Catalogs())
        {
            var w = catalog["w11_ba1"].Data;
            Assert.Equal(0x00083E0Eu, (uint)w.Flags);
            Assert.Equal(2, w.FiringModes.Count);
            var fire1 = w.Slots[0];
            Assert.Equal((3, 150, 120, 75), ((int)fire1.UsedAmmo, (int)fire1.ShotDelay, (int)fire1.ActiveFrames,
                (int)fire1.DelayBeforeFiring));
            Assert.Equal(1, w.Slots[2].TriggeredBy);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W4_psm_values()
    {
        foreach (var (_, catalog) in Catalogs())
        {
            var w = catalog["w4_psm"].Data;
            Assert.Equal(0x00100104u, (uint)w.Flags);
            Assert.Equal(30, w.Slots[0].ActiveFrames);
        }
    }

    /// <summary>
    /// The laser vector (OniSplit's Stiffness/AdditionalAzimuth/AdditionalElevation) is a unit vector within 1° of firing
    /// mode 0's Direction (w4_psm, w5_sbg, w7_scc differ by 1°, the others by less than 0.01°); w10_sni and w12_ba2 have none.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Laser_direction_is_within_a_degree_of_the_firing_direction()
    {
        int checkedCount = 0;
        foreach (var (set, _, _, r) in Weapons())
        {
            if (r.Name is "w10_sni" or "w12_ba2")
            {
                Assert.Equal(Vector3.Zero, r.LaserDirection);
                continue;
            }
            Assert.Equal(1f, r.LaserDirection.Length(), 1e-4f);
            float dot = Vector3.Dot(r.LaserDirection, Vector3.Normalize(r.FiringModes[0].Direction));
            Assert.True(dot >= 0.9998f, $"{set} {r.Name}: laser · firing direction = {dot}");
            checkedCount++;
        }
        Assert.Equal(2 * 10, checkedCount);
    }

    /// <summary>Every shot slot's local +Y (matrix row 2) is the barrel: its firing mode's Direction (TriggeredBy 1 = mode 1).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Shot_slot_Y_axis_is_the_barrel()
    {
        int checkedCount = 0;
        foreach (var (set, _, _, r) in Weapons())
            foreach (var slot in r.Slots.Where(s => s.IsShot))
            {
                var mode = r.FiringModes[slot.TriggeredBy == 1 ? 1 : 0];
                var y = new Vector3(slot.Transform.M21, slot.Transform.M22, slot.Transform.M23);
                float dot = Vector3.Dot(Vector3.Normalize(y), Vector3.Normalize(mode.Direction));
                Assert.True(dot >= 0.9999f, $"{set} {r.Name} {slot.ClassName}: Y · direction = {dot}");
                checkedCount++;
            }
        Assert.Equal(2 * 13, checkedCount);
    }

    /// <summary>All 12 have a mesh and an ammo icon; w1–w9 also have the meter's empty/fill bars and both floor glows.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_weapon_has_a_mesh_and_the_real_ten_have_meters()
    {
        foreach (var (set, catalog) in Catalogs())
        {
            Assert.Equal(12, catalog.Count);
            Assert.All(Real, name => Assert.True(catalog.ContainsKey(name), $"{set} {name}"));
            foreach (var w in catalog.Values)
            {
                Assert.True(w.Mesh is { TriangleCount: > 0 } && w.MeshTexture is not null, $"{set} {w.Name}: mesh");
                Assert.True(w.AmmoIcon is not null, $"{set} {w.Name}: ammo icon");
                Assert.Empty(w.Issues);
            }
            foreach (var name in Real.Where(n => n != "w11_ba1"))
            {
                var w = catalog[name];
                Assert.True(w.AmmoEmpty is not null && w.AmmoFill is not null && w.Glow is not null && w.GlowAmmo is not null,
                    $"{set} {name}: meter and glow");
            }
            Assert.Equal(new[] { "w1_tap", "w2_sap", "w3_phr", "w7_scc", "w8_mbo" },
                catalog.Values.Where(w => w.Crosshair is not null).Select(w => w.Name).OrderBy(n => n, StringComparer.Ordinal));
            Assert.Equal(new[] { "w11_ba1", "w3_phr", "w5_sbg", "w7_scc", "w8_mbo", "w9_scr" },
                catalog.Values.Where(w => w.IsRifle).Select(w => w.Name).OrderBy(n => n, StringComparer.Ordinal));
        }
    }

    private static string T(float v) => OniSplitXml.Text(v);
    private static string T(Vector3 v) => $"{T(v.X)} {T(v.Y)} {T(v.Z)}";
    private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>OniSplit's colour text: "R G B", plus " A" when alpha is not 255.</summary>
    private static string Color(uint argb)
    {
        uint a = argb >> 24, r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
        return a == 255 ? $"{r} {g} {b}" : $"{r} {g} {b} {a}";
    }

    /// <summary>Token by token; numbers within 1e-5 (absolute, or relative for large values).</summary>
    private static bool Same(string ours, string theirs)
    {
        var a = ours.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var b = theirs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == b[i]) continue;
            if (!double.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ||
                !double.TryParse(b[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)) return false;
            if (Math.Abs(x - y) > 1e-5 * Math.Max(1, Math.Abs(y))) return false;
        }
        return true;
    }
}
