using System.Globalization;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitCharacterTests
{
    /// <summary>OniSplit names that differ from ours (typos in its enums).</summary>
    private static string Alias(string name) => name switch { "TeamBatle" => "TeamBattle", "Glanc" => "Glance", _ => name };

    /// <summary>Every CHAR object of every level against OniSplit's BINACJBOCharacter.xml (positions ±0.1, rotations ±0.01°).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Placements_match_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                file.TryFind(PlacementLoader.CharacterBinaryName, out int index);
                var ours = Objc.Parse(Bina.ReadData(new InstanceRef(file, index)), file.FileName).Objects
                    .Where(o => o.Type == CharObjects.Id).Select(o => CharObjects.Read(o, file.FileName)).ToList();
                var xml = XDocument.Load(Path.Combine(RealData.Reference!, set, $"level{n}_Final", "xml-chars", "BINACJBOCharacter.xml"))
                    .Descendants("CHAR").ToList();
                if (ours.Count != xml.Count)
                {
                    failures.Add($"{set} level{n}: {ours.Count} CHAR objects, OniSplit {xml.Count}");
                    continue;
                }
                for (int i = 0; i < ours.Count; i++)
                {
                    string? problem = Compare(ours[i], xml[i]);
                    if (problem is not null) failures.Add($"{set} level{n} CHAR {ours[i].Id}: {problem}");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.Equal(2 * 974, compared);
    }

    private static string? Compare(CharObject c, XElement x)
    {
        string V(string path) => path.Split('/').Aggregate(x, (e, name) => e.Element(name)!).Value.Trim();
        string Names(string path) => string.Join(" ", V(path).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Alias)
            .OrderBy(s => s, StringComparer.Ordinal));
        string Sorted<T>(T value) where T : struct, Enum => string.Join(" ", OniSplitXml.Names(value).Split(' ',
            StringSplitOptions.RemoveEmptyEntries).OrderBy(s => s, StringComparer.Ordinal));

        var position = OniSplitXml.Floats(V("Header/Position"));
        var rotation = OniSplitXml.Floats(V("Header/Rotation"));
        if ((uint)(int)x.Attribute("Id")! != c.Id) return $"id {c.Id} vs {x.Attribute("Id")!.Value}";
        if ((c.EditorFlags == 1 ? "Locked" : c.EditorFlags == 0 ? "" : $"0x{c.EditorFlags:X}") != V("Header/Flags")) return "editor flags";
        if (Math.Abs(c.Position.X - position[0]) > 0.1 || Math.Abs(c.Position.Y - position[1]) > 0.1 || Math.Abs(c.Position.Z - position[2]) > 0.1)
            return $"position {c.Position} vs {V("Header/Position")}";
        if (Math.Abs(c.Rotation.X - rotation[0]) > 0.01 || Math.Abs(c.Rotation.Y - rotation[1]) > 0.01 || Math.Abs(c.Rotation.Z - rotation[2]) > 0.01)
            return $"rotation {c.Rotation} vs {V("Header/Rotation")}";

        var ours = new List<string>
        {
            Sorted(c.Flags), c.ClassName, c.Name, c.Weapon, string.Join("|", c.Scripts), I(c.AdditionalHealth), c.Job.ToString(),
            I(c.PatrolPath), I(c.CombatId), I(c.MeleeId), I(c.NeutralId), string.Join(" ", c.Inventory), c.Team.ToString(),
            I((int)c.AmmoPercentage), string.Join(" ", c.Alert), I((int)c.AlarmGroups), string.Join(" ", c.Pursuit),
            c.LostContact.ToString(),
        };
        var osd = x.Element("OSD")!;
        var theirs = new List<string>
        {
            Names("OSD/Flags"), V("OSD/Class"), V("OSD/Name"), V("OSD/Weapon"),
            string.Join("|", osd.Element("Scripts")!.Elements().Select(e => e.Value.Trim())), V("OSD/AdditionalHealth"),
            Alias(V("OSD/Job/Type")), V("OSD/Job/PatrolPathId"), V("OSD/Behaviors/CombatId"), V("OSD/Behaviors/MeleeId"),
            V("OSD/Behaviors/NeutralId"),
            string.Join(" ", osd.Element("Inventory")!.Elements().SelectMany(e => new[] { e.Element("Use")!.Value, e.Element("Drop")!.Value })),
            V("OSD/Team"), V("OSD/AmmoPercentage"), string.Join(" ", osd.Element("Alert")!.Elements().Select(e => e.Value.Trim())),
            V("OSD/AlarmGroups"),
            string.Join(" ", osd.Element("Pursuit")!.Elements().Take(4).Select(e => Alias(e.Value.Trim()))), V("OSD/Pursuit/Lost"),
        };
        int at = Enumerable.Range(0, ours.Count).FirstOrDefault(i => ours[i] != theirs[i], -1);
        return at < 0 ? null : $"field {at}: ours '{ours[at]}', OniSplit '{theirs[at]}'";
    }

    private static string I(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Every class's body set, textures, collection and size against OniSplit's ONCC and TRMA XML.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Classes_match_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in set == "ae" ? new[] { 0 } : data.LevelNumbers.ToArray())
            {
                using var files = data.OpenFiles(n);
                string xml = Path.Combine(RealData.Reference!, set, $"level{n}_Final", n == 0 ? "xml" : "xml-chars");
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    var oncc = new InstanceRef(files.Level, d.Index);
                    var r = Oncc.Read(oncc);
                    var x = OniSplitXml.Root(OniSplitXml.FileFor(xml, d.Name!));
                    string Name(int link) => files.LinkedDescriptor(oncc, link)?.Name ?? "";
                    var ours = $"{Name(r.BodySet)} {Name(r.BodyTextures)} {Name(r.Animations)} {OniSplitXml.Text(r.MinBodySize)} {OniSplitXml.Text(r.MaxBodySize)}";
                    var theirs = $"{x.Element("BodySet")!.Value} {x.Element("BodyTextures")!.Value} {x.Element("Animations")!.Value} " +
                                 $"{x.Element("MinBodySizeFactor")!.Value} {x.Element("MaxBodySizeFactor")!.Value}";
                    if (Numbers(ours) != Numbers(theirs)) failures.Add($"{set} {files.Level.FileName} {d.Name}: ours '{ours}', OniSplit '{theirs}'");

                    var textures = files.Resolve(oncc, r.BodyTextures)!.Value;
                    var ourNames = Trma.Read(textures).Select(l => files.LinkedDescriptor(textures, l)?.Name ?? "");
                    var theirNames = OniSplitXml.Root(OniSplitXml.FileFor(xml, Name(r.BodyTextures))).Element("Textures")!
                        .Elements().Select(e => e.Value.Trim());
                    if (!ourNames.SequenceEqual(theirNames)) failures.Add($"{set} {files.Level.FileName} {d.Name}: texture names differ");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.Equal(124 + 566, compared);
    }

    /// <summary>
    /// The firearm fields of every class (AE level0, vanilla level files) against OniSplit's ONCC XML: weapon hand,
    /// damage factors, boss shield, aim prediction, the 13 weapon skills and the CBPM materials (inline in the XML).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Armed_fields_match_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in set == "ae" ? new[] { 0 } : data.LevelNumbers.ToArray())
            {
                using var files = data.OpenFiles(n);
                string xml = Path.Combine(RealData.Reference!, set, $"level{n}_Final", n == 0 ? "xml" : "xml-chars");
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    var oncc = new InstanceRef(files.Level, d.Index);
                    var armed = Oncc.ReadArmed(oncc);
                    var shooter = CombatClassLoader.LoadShooter(files, oncc).BodyMaterials;
                    var doc = XDocument.Load(OniSplitXml.FileFor(xml, d.Name!)).Root!;
                    var x = doc.Elements().First();
                    string F(float v) => OniSplitXml.Text(v);
                    var t = armed.Targeting;
                    var ours = string.Join(" | ", armed.LeftHanded ? "1" : "0", string.Join(" ", armed.DamageFactors.Select(F)),
                        F(armed.BossShieldProtectAmount),
                        $"{F(t.StartleMissAngle)} {F(t.StartleMissDistance)} {F(t.PredictAmount)} {I(t.PredictPositionDelayFrames)} {I(t.PredictDelayFrames)} {I(t.PredictVelocityFrames)} {I(t.PredictTrendFrames)}",
                        string.Join(" / ", armed.WeaponSkills.Select(k =>
                            $"{F(k.RecoilCompensation)} {F(k.BestAimingAngle)} {F(k.ShotGroupError)} {F(k.ShotGroupDecay)} {F(k.ShootingInaccuracyMultiplier)} {I(k.MinShotDelay)} {I(k.MaxShotDelay)}")),
                        string.Join(" ", shooter));
                    string cbpmId = x.Element("BodyMaterials")!.Value.Trim().TrimStart('#');
                    var cbpm = doc.Elements("CBPM").FirstOrDefault(e => e.Attribute("id")?.Value == cbpmId);
                    var theirs = string.Join(" | ", x.Element("WeaponHand")!.Value.Trim(),
                        string.Join(" ", x.Element("DamageFactors")!.Elements().Select(e => e.Value.Trim())),
                        x.Element("BossShieldProtectAmount")!.Value.Trim(),
                        string.Join(" ", x.Element("AIConstants")!.Element("Targeting")!.Elements().Select(e => e.Value.Trim())),
                        string.Join(" / ", x.Element("AIConstants")!.Element("WeaponSkills")!.Elements()
                            .Select(k => string.Join(" ", k.Elements().Select(e => e.Value.Trim())))),
                        cbpm is null ? string.Join(" ", Enumerable.Repeat("Default", Bones.Count))
                            : string.Join(" ", cbpm.Element("Materials")!.Elements().Select(e => e.Value.Trim() is { Length: > 4 } m ? m[4..] : "Default")));
                    if (Numbers(ours) != Numbers(theirs)) failures.Add($"{set} {files.Level.FileName} {d.Name}:\n  ours    {ours}\n  OniSplit {theirs}");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(10))}");
        Assert.Equal(124 + 566, compared);
    }

    /// <summary>
    /// The AI block of every class (AE level0, vanilla level files) against OniSplit's ONCC XML (AIConstants without the
    /// dazed frames, aim prediction and weapon skills, which the tests above cover): flags, rotation speed, dodge timing,
    /// combat delays and chances, default CMBT and MELE ids, the vocalisations, the vision cone, the six timers and the
    /// hearing acuity.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Ai_block_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in set == "ae" ? new[] { 0 } : data.LevelNumbers.ToArray())
            {
                using var files = data.OpenFiles(n);
                string xml = Path.Combine(RealData.Reference!, set, $"level{n}_Final", n == 0 ? "xml" : "xml-chars");
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    var ai = Oncc.ReadAi(new InstanceRef(files.Level, d.Index));
                    var a = OniSplitXml.Root(OniSplitXml.FileFor(xml, d.Name!)).Element("AIConstants")!;
                    string F(float v) => OniSplitXml.Text(v);
                    var v = ai.Vision;
                    var ours = string.Join(" | ", string.Join(" ", OniSplitXml.Names(ai.Flags).Split(' ', StringSplitOptions.RemoveEmptyEntries)),
                        $"{F(ai.RotationSpeed)} {I(ai.DodgeReactFrames)} {F(ai.DodgeTimeScale)} {F(ai.DodgeWeightScale)}",
                        $"{I(ai.DeadMakeSureDelay)} {I(ai.InvestigateBodyDelay)} {I(ai.LostContactDelay)} {I(ai.DeadTauntChance)} {I(ai.GoForGunChance)} {I(ai.RunPickupChance)} {I(ai.DefaultCombatId)} {I(ai.DefaultMeleeId)}",
                        string.Join(" ", ai.Vocalisations.Chances.Select(I)), string.Join(" ", ai.Vocalisations.Lines.Select(l => $"[{l}]")),
                        $"{F(v.CentralDistance)} {F(v.PeripheralDistance)} {F(v.VerticalRange)} {F(v.CentralRange)} {F(v.CentralMax)} {F(v.PeripheralRange)} {F(v.PeripheralMax)}",
                        $"{I(ai.ContactDefiniteTicks)} {I(ai.ContactStrongTicks)} {I(ai.ContactWeakTicks)} {I(ai.AlertHighTicks)} {I(ai.AlertMediumTicks)} {I(ai.AlertLowTicks)} {F(ai.EarshotRadius)}");
                    string X(string name) => a.Element(name)!.Value.Trim();
                    var sounds = a.Element("SoundConstants")!.Elements().Select(e => e.Value.Trim()).ToList();
                    var theirs = string.Join(" | ", X("Flags"),
                        $"{X("RotationSpeed")} {X("DodgeReactFrames")} {X("DodgeTimeScale")} {X("DodgeWeightScale")}",
                        string.Join(" ", new[] { "DeadMakeSureDelay", "InvestigateBodyDelay", "LostContactDelay", "DeadTauntChance",
                            "GoForGunChance", "RunPickupChance", "CombatId", "MeleeId" }.Select(X)),
                        string.Join(" ", sounds.Take(10)), string.Join(" ", sounds.Skip(10).Select(l => $"[{l}]")),
                        string.Join(" ", a.Element("VisionConstants")!.Elements().Select(e => e.Value.Trim())),
                        string.Join(" ", new[] { "HostileThreatDefiniteTimer", "HostileThreatStrongTimer", "HostileThreatWeakTimer",
                            "FriendlyThreatDefiniteTimer", "FriendlyThreatStrongTimer", "FriendlyThreatWeakTimer", "EarshotRadius" }.Select(X)));
                    if (Numbers(ours) != Numbers(theirs)) failures.Add($"{set} {files.Level.FileName} {d.Name}:\n  ours     {ours}\n  OniSplit {theirs}");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(10))}");
        Assert.Equal(124 + 566, compared);
    }

    /// <summary>Tokens that parse as numbers become float32 round-trip text (OniSplit prints more digits).</summary>
    private static string Numbers(string text) => string.Join(" ", text.Split(' ').Select(t =>
        float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? OniSplitXml.Text(f) : t));

    /// <summary>Konoko resists half of MajorStun's stun and a quarter of MinorKnockdown (particles.md §6.1).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_damage_factors()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var konoko = CharacterLoader.Find(files, "konoko_generic")!.Value;
            var armed = Oncc.ReadArmed(konoko);
            Assert.Equal(new[] { 0f, 0, 0.5f, 0.25f, 0, 0, 0 }, armed.DamageFactors);
            Assert.False(armed.LeftHanded);
            var materials = CombatClassLoader.LoadShooter(files, konoko).BodyMaterials;
            Assert.Equal("Flesh", materials[(int)Bone.Head]);
            Assert.Equal("Armor", materials[(int)Bone.Chest]);
            Assert.Equal("Cloth", materials[(int)Bone.Pelvis]);
        }
    }

    /// <summary>Only ninjas hold the weapon in the left hand (weapons.md §2.1).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Only_ninjas_are_left_handed()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var left = new SortedSet<string>(StringComparer.Ordinal);
            int classes = 0;
            foreach (int n in set == "ae" ? new[] { 0 } : data.LevelNumbers.ToArray())
            {
                using var files = data.OpenFiles(n);
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    classes++;
                    if (Oncc.ReadArmed(new InstanceRef(files.Level, d.Index)).LeftHanded) left.Add(d.Name!);
                }
            }
            Assert.True(classes > 100);
            Assert.NotEmpty(left);
            Assert.All(left, name => Assert.True(name.Contains("ninja"), $"{set}: {name} is left-handed"));
        }
    }
}
