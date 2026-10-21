using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The OBJC level objects of every level against docs/formats/level-objects.md (§0 counts, test oracles) and OniSplit.</summary>
public class LevelObjectRealDataTests
{
    /// <summary>Per level: DOOR/CONS/TRGV/TRIG/TURR counts (level-objects.md §0, AE = vanilla).</summary>
    private static readonly Dictionary<int, string> Survey = new()
    {
        [1] = "97/21/80/3/0", [2] = "27/17/28/21/7", [3] = "56/11/37/0/0", [4] = "14/7/44/0/0", [6] = "44/17/51/23/0",
        [8] = "52/14/103/47/13", [9] = "30/14/42/0/0", [10] = "44/10/69/0/0", [11] = "67/11/30/56/12",
        [12] = "6/0/87/0/0", [13] = "12/0/20/7/3", [14] = "59/15/80/29/10", [18] = "51/21/70/93/17",
        [19] = "43/12/46/12/2",
    };

    private static IEnumerable<(string Set, int Level, InstanceFile File)> Levels(params int[] only)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers.Where(n => only.Length == 0 || only.Contains(n)))
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                yield return (set, n, file);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Counts_per_level_match_the_survey()
    {
        int levels = 0;
        foreach (var (set, n, file) in Levels())
        {
            var r = LevelObjectLists.Read(file);
            Assert.Empty(r.Issues);
            Assert.True(Survey.TryGetValue(n, out var expected), $"{set} level {n} is not in the survey");
            Assert.Equal(expected, $"{r.Doors.Count}/{r.Consoles.Count}/{r.TriggerVolumes.Count}/{r.LaserTriggers.Count}/{r.Turrets.Count}");
            if (n == 1) Assert.Equal((146, 393, 456), (r.Flags.Count, r.Furniture.Count, r.Particles.Count));
            if (n == 2) Assert.Equal((104, 196, 152), (r.Flags.Count, r.Furniture.Count, r.Particles.Count));
            levels++;
        }
        Assert.Equal(28, levels);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_object_lists_are_byte_identical_in_both_sets()
    {
        var names = new[]
        {
            LevelObjectLists.DoorBinaryName, LevelObjectLists.ConsoleBinaryName, LevelObjectLists.TriggerVolumeBinaryName,
            LevelObjectLists.FlagBinaryName, LevelObjectLists.FurnitureBinaryName, LevelObjectLists.ParticleBinaryName,
            LevelObjectLists.LaserTriggerBinaryName, LevelObjectLists.TurretBinaryName,
        };
        var bySet = new Dictionary<string, Dictionary<string, byte[]>>();
        foreach (var (set, n, file) in Levels())
        {
            var blocks = bySet.TryGetValue(set, out var b) ? b : bySet[set] = new Dictionary<string, byte[]>();
            foreach (var name in names)
                if (file.TryFind(name, out int index))
                    blocks[$"{n} {name}"] = Bina.ReadData(new InstanceRef(file, index));
        }
        var ae = bySet["ae"];
        var vanilla = bySet["vanilla"];
        Assert.Equal(ae.Keys.OrderBy(k => k), vanilla.Keys.OrderBy(k => k));
        Assert.All(ae, kv => Assert.True(kv.Value.AsSpan().SequenceEqual(vanilla[kv.Key]), kv.Key));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_doors()
    {
        foreach (var (_, _, file) in Levels(1))
        {
            var doors = LevelObjectLists.Read(file).Doors;
            var histogram = doors.GroupBy(d => (int)d.Flags).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                .Select(g => $"0x{g.Key:X}:{g.Count()}");
            Assert.Equal("0x4:24 0x85:18 0x84:16 0x104:12 0x5:10 0x15:10 0x115:6 0x105:1", string.Join(" ", histogram));
            Assert.All(doors, d => Assert.Empty(d.Events));
            Assert.All(doors, d => Assert.Equal(0, d.KeyId));

            var d1 = doors.Single(d => d.ObjectId == 7233);
            Assert.Equal((1, "wh_door1dbl", (DoorFlags)0x85, 900f), (d1.DoorId, d1.ClassName, d1.Flags, d1.SquaredActivationRadius));
            Assert.Equal(new Vector3(-652, 0, -753), d1.Position);
            Assert.Equal(new Vector3(-652, 16.5f, -753), d1.Center);

            var d6 = doors.Single(d => d.ObjectId == 7238);
            Assert.Equal((6, "wh_door1side", (DoorFlags)0x115), (d6.DoorId, d6.ClassName, d6.Flags));
            Assert.Equal("_DOOR _WH_CON5", d6.Texture1, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("", d6.Texture2);

            var d101 = doors.Single(d => d.DoorId == 101);
            Assert.Equal((9095u, "no_2", 225f), (d101.ObjectId, d101.ClassName, d101.SquaredActivationRadius));
            Assert.Equal(doors.Count, doors.Select(d => d.DoorId).Distinct().Count());
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_consoles()
    {
        foreach (var (_, _, file) in Levels(1))
        {
            var consoles = LevelObjectLists.Read(file).Consoles;
            var c2 = consoles.Single(c => c.ObjectId == 7380);
            Assert.Equal((2, "console0", ConsoleFlags.InitialActive), (c2.ConsoleId, c2.ClassName, c2.Flags));
            Assert.Equal(("_con_INACTIVE", "_con_WH1", "_con_USED"), (c2.InactiveScreen, c2.ActiveScreen, c2.UsedScreen));
            Assert.Equal(new[] { new ObjectEvent(ObjectEventType.Script, "unlock1", 0) }, c2.Events);

            var c6 = consoles.Single(c => c.ObjectId == 7796);
            Assert.Equal((6, "console_alarm"), (c6.ConsoleId, c6.ClassName));
            Assert.Equal(new[]
            {
                new ObjectEvent(ObjectEventType.Script, "alarm_trig", 0), new ObjectEvent(ObjectEventType.ActivateAlarm, null, 4),
            }, c6.Events);
            file.TryFind(LevelObjectLists.ConsoleBinaryName, out int index);
            var raw = Objc.Parse(Bina.ReadData(new InstanceRef(file, index)), "t").Objects.Single(o => o.Id == 7796);
            Assert.Equal(332, raw.Data.Length);

            Assert.Equal(new uint[] { 7800, 10704 }, consoles.Where(c => c.ConsoleId == 7).Select(c => c.ObjectId).OrderBy(i => i));
            Assert.Equal("0x0:1 0x8:19 0x40:1", string.Join(" ", consoles.GroupBy(c => (int)c.Flags).OrderBy(g => g.Key)
                .Select(g => $"0x{g.Key:X}:{g.Count()}")));
            Assert.All(consoles, c => Assert.Equal(ObjectEventType.Script, c.Events[0].Type));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_trigger_volumes()
    {
        foreach (var (_, _, file) in Levels(1))
        {
            var volumes = LevelObjectLists.Read(file).TriggerVolumes;
            var tv4 = volumes.Single(v => v.ObjectId == 7383);
            Assert.Equal(("intro_enemies_tv", 4, "intro_enemies", (TriggerVolumeFlags)0x81, 0xFFFFFF01u),
                (tv4.Name, tv4.VolumeId, tv4.Entry, tv4.Flags, tv4.TeamMask));
            AssertNear(new Vector3(-194.27f, 0, -668.19f), tv4.Corner, 0.01f);
            AssertNear(new Vector3(-173.27f, 86, -637.19f), tv4.Corner + tv4.Size, 0.01f);

            var tv75 = volumes.Single(v => v.Name == "tv75");
            Assert.Equal(("targets_gone", (TriggerVolumeFlags)0x80, new Vector3(400, 31, 270)), (tv75.Inside, tv75.Flags, tv75.Size));

            Assert.Equal("0x0:6 0x80:17 0x81:56 0x84:1", string.Join(" ", volumes.GroupBy(v => (int)v.Flags).OrderBy(g => g.Key)
                .Select(g => $"0x{g.Key:X}:{g.Count()}")));
            Assert.Equal((68, 4, 7), (volumes.Count(v => v.Entry != ""), volumes.Count(v => v.Inside != ""), volumes.Count(v => v.Exit != "")));
            Assert.Equal(volumes.Count, volumes.Select(v => v.VolumeId).Distinct().Count());
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_particles_flags_and_laser_triggers()
    {
        foreach (var (_, _, file) in Levels(1))
        {
            var r = LevelObjectLists.Read(file);
            Assert.Equal(86, r.Particles.Count(p => p.Tag != ""));
            Assert.Equal(47, r.Particles.Count(p => !p.CreatedAtStart));
            Assert.Equal(3, r.Particles.Count(p => p.Tag == "forcefield1"));
            Assert.Equal(3, r.Particles.Count(p => p.Tag == "forcefield2"));
            Assert.All(r.Particles.Where(p => p.Tag.StartsWith("forcefield")), p =>
                Assert.Equal(("forcefield_e01", true), (p.ClassName, p.CreatedAtStart)));

            var green = r.Flags.First();
            Assert.Equal(new byte[] { 0x00, 0xFF, 0x00, 0xFF }, BitConverter.GetBytes(green.Color));
            var f7023 = r.Flags.Single(f => f.FlagId == 7023);
            AssertNear(new Vector3(-781.44f, -298.0f, -500.06f), f7023.Position, 0.01f);
            Assert.Equal(221.01f, f7023.Rotation.Y, 0.01f);
            var f95 = r.Flags.Single(f => f.FlagId == 95);
            AssertNear(new Vector3(430.80f, 0.0f, -76.35f), f95.Position, 0.01f);
            Assert.Equal(90f, f95.Rotation.Y, 0.01f);
            Assert.Equal(MathF.PI / 2, f95.Facing, 4);
            Assert.Equal(r.Flags.Count, r.Flags.Select(f => f.FlagId).Distinct().Count());

            Assert.Equal(new[] { 1, 2, 3 }, r.LaserTriggers.Select(t => t.TriggerId).OrderBy(i => i));
            Assert.All(r.LaserTriggers, t => Assert.Equal(("trigger_long", 0.5f, 1, true, 0u),
                (t.ClassName, t.Speed, t.EmitterCount, t.Flags.HasFlag(LaserTriggerFlags.PingPong), t.LaserColor & 0xFFFF)));
            Assert.Equal(39, r.Furniture.Count(f => f.ParticleTag != ""));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2_events_and_turrets()
    {
        foreach (var (_, _, file) in Levels(2))
        {
            var r = LevelObjectLists.Read(file);
            Assert.All(r.LaserTriggers, t => Assert.Contains(t.Events, e => e.Type == ObjectEventType.ActivateTurret));
            Assert.Equal(new[] { 1, 2, 3, 20, 20, 20, 20 }, r.Turrets.Select(t => t.TurretId).OrderBy(i => i));
            var c6 = r.Consoles.Single(c => c.ConsoleId == 6);
            Assert.Equal(new[] { ObjectEventType.Script, ObjectEventType.ActivateConsole }, c6.Events.Select(e => e.Type));
            Assert.Equal(5, c6.Events[1].TargetId);
            Assert.Equal(2, r.Consoles.Single(c => c.ConsoleId == 4).Events.Count(e => e.Type == ObjectEventType.Script));
            Assert.Equal("0x4:10 0x14:7 0x15:7", string.Join(" ", r.Doors.GroupBy(d => (int)d.Flags).Where(g => g.Count() > 1)
                .OrderBy(g => g.Key).Select(g => $"0x{g.Key:X}:{g.Count()}")));
        }
    }

    /// <summary>OniSplit's flag names per object type (its enums), mapped to bits.</summary>
    private static readonly Dictionary<string, Dictionary<string, uint>> FlagNames = new()
    {
        ["DOOR"] = Enum.GetValues<DoorFlags>().Where(f => f != 0).ToDictionary(f => f.ToString(), f => (uint)f),
        ["CONS"] = Enum.GetValues<ConsoleFlags>().Where(f => f != 0).ToDictionary(f => f.ToString(), f => (uint)f),
        ["TRGV"] = new()
        {
            ["OneTimeEnter"] = 0x1, ["OneTimeInside"] = 0x2, ["OneTimeExit"] = 0x4, ["EnterDisabled"] = 0x8,
            ["InsideDisabled"] = 0x10, ["ExitDisabled"] = 0x20, ["Disabled"] = 0x40, ["PlayerOnly"] = 0x80,
        },
        ["PART"] = new() { ["NotInitiallyCreated"] = 0x2 },
        ["TRIG"] = new() { ["InitialActive"] = 0x8, ["ReverseAnim"] = 0x10, ["PingPong"] = 0x20 },
    };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_level_1_object_matches_OniSplit_xml()
    {
        foreach (var (set, _, file) in Levels(1))
        {
            var r = LevelObjectLists.Read(file);
            string folder = Path.Combine(RealData.Reference!, set, "level1_Final", "xml");
            int compared = 0;

            foreach (var x in Objects(folder, LevelObjectLists.DoorBinaryName, "DOOR"))
            {
                var d = r.Doors.Single(o => o.ObjectId == Id(x));
                var osd = x.Element("OSD")!;
                Header(x, d.Position, d.Rotation);
                Assert.Equal(osd.Element("Class")!.Value, d.ClassName);
                Assert.Equal(Int(osd, "DoorId"), d.DoorId);
                Assert.Equal(Int(osd, "KeyId"), d.KeyId);
                Assert.Equal(Flags(osd, "DOOR"), (uint)d.Flags);
                AssertNear(Vec(osd, "Center"), d.Center, 1e-4f);
                Assert.Equal(Float(osd, "SquaredActivationRadius"), d.SquaredActivationRadius);
                Assert.Equal(osd.Element("Texture1")!.Value, d.Texture1, StringComparer.OrdinalIgnoreCase);
                Assert.Equal(osd.Element("Texture2")!.Value, d.Texture2, StringComparer.OrdinalIgnoreCase);
                Assert.Equal(Events(osd), d.Events);
                compared++;
            }
            foreach (var x in Objects(folder, LevelObjectLists.ConsoleBinaryName, "CONS"))
            {
                var c = r.Consoles.Single(o => o.ObjectId == Id(x));
                var osd = x.Element("OSD")!;
                Header(x, c.Position, c.Rotation);
                Assert.Equal(osd.Element("Class")!.Value, c.ClassName);
                Assert.Equal(Int(osd, "ConsoleId"), c.ConsoleId);
                Assert.Equal(Flags(osd, "CONS"), (uint)c.Flags);
                Assert.Equal(osd.Element("InactiveTexture")!.Value, c.InactiveScreen);
                Assert.Equal(osd.Element("ActiveTexture")!.Value, c.ActiveScreen);
                Assert.Equal(osd.Element("TriggeredTexture")!.Value, c.UsedScreen);
                Assert.Equal(Events(osd), c.Events);
                compared++;
            }
            foreach (var x in Objects(folder, LevelObjectLists.TriggerVolumeBinaryName, "TRGV"))
            {
                var v = r.TriggerVolumes.Single(o => o.ObjectId == Id(x));
                var osd = x.Element("OSD")!;
                Header(x, v.Corner, v.Rotation);
                Assert.Equal(osd.Element("Name")!.Value, v.Name);
                var scripts = osd.Element("Scripts")!;
                Assert.Equal((scripts.Element("Entry")!.Value, scripts.Element("Inside")!.Value, scripts.Element("Exit")!.Value),
                    (v.Entry, v.Inside, v.Exit));
                Assert.Equal((uint)Int(osd, "Teams"), v.TeamMask & 0xFF);
                Assert.Equal(0xFFFFFF00u, v.TeamMask & 0xFFFFFF00u);
                AssertNear(Vec(osd, "Size"), v.Size, 1e-4f);
                Assert.Equal((Int(osd, "TriggerVolumeId"), Int(osd, "ParentId")), (v.VolumeId, v.ParentId));
                Assert.Equal(Flags(osd, "TRGV"), (uint)v.Flags);
                compared++;
            }
            foreach (var x in Objects(folder, LevelObjectLists.FlagBinaryName, "FLAG"))
            {
                var f = r.Flags.Single(o => o.ObjectId == Id(x));
                var osd = x.Element("OSD")!;
                Header(x, f.Position, f.Rotation);
                var rgb = OniSplitXml.Floats(osd.Element("Color")!.Value);
                Assert.Equal(rgb, new float[] { (f.Color >> 16) & 0xFF, (f.Color >> 8) & 0xFF, f.Color & 0xFF });
                Assert.Equal(0xFFu, f.Color >> 24);
                Assert.Equal(Int(osd, "FlagId"), f.FlagId);
                Assert.Equal(osd.Element("Notes")!.Value, f.Notes);
                compared++;
            }
            foreach (var x in Objects(folder, LevelObjectLists.FurnitureBinaryName, "FURN"))
            {
                var f = r.Furniture.Single(o => o.ObjectId == Id(x));
                var osd = x.Element("OSD")!;
                Header(x, f.Position, f.Rotation);
                Assert.Equal((osd.Element("Class")!.Value, osd.Element("Particle")!.Value), (f.ClassName, f.ParticleTag));
                compared++;
            }
            foreach (var x in Objects(folder, LevelObjectLists.ParticleBinaryName, "PART"))
            {
                var p = r.Particles.Single(o => o.ObjectId == Id(x));
                var osd = x.Element("OSD")!;
                Header(x, p.Position, p.Rotation);
                Assert.Equal((osd.Element("Class")!.Value, osd.Element("Tag")!.Value), (p.ClassName, p.Tag));
                Assert.Equal(Flags(osd, "PART"), p.Flags);
                var scale = OniSplitXml.Floats(osd.Element("DecalScale")!.Value);
                Assert.Equal(new Vector2(scale[0], scale[1]), p.DecalScale);
                compared++;
            }
            foreach (var x in Objects(folder, LevelObjectLists.LaserTriggerBinaryName, "TRIG"))
            {
                var t = r.LaserTriggers.Single(o => o.ObjectId == Id(x));
                var osd = x.Element("OSD")!;
                Header(x, t.Position, t.Rotation);
                Assert.Equal(osd.Element("Class")!.Value, t.ClassName);
                Assert.Equal(Int(osd, "TriggerId"), t.TriggerId);
                Assert.Equal(Flags(osd, "TRIG"), (uint)t.Flags);
                var rgb = OniSplitXml.Floats(osd.Element("LaserColor")!.Value);
                Assert.Equal(rgb, new float[] { (t.LaserColor >> 16) & 0xFF, (t.LaserColor >> 8) & 0xFF, t.LaserColor & 0xFF });
                Assert.Equal((Float(osd, "StartPosition"), Float(osd, "Speed")), (t.StartPosition, t.Speed));
                Assert.Equal((Int(osd, "EmitterCount"), Int(osd, "TimeOn"), Int(osd, "TimeOff")), (t.EmitterCount, t.TimeOn, t.TimeOff));
                Assert.Equal(Events(osd), t.Events);
                compared++;
            }
            Assert.Equal(97 + 21 + 80 + 146 + 393 + 456 + 3, compared);
        }
    }

    private static IEnumerable<XElement> Objects(string folder, string binaryName, string type) =>
        XDocument.Load(OniSplitXml.FileFor(folder, binaryName)).Root!.Element("Objects")!.Elements(type);

    private static uint Id(XElement x) => uint.Parse(x.Attribute("Id")!.Value, CultureInfo.InvariantCulture);
    private static int Int(XElement osd, string name) => int.Parse(osd.Element(name)!.Value, CultureInfo.InvariantCulture);
    private static float Float(XElement osd, string name) => float.Parse(osd.Element(name)!.Value, CultureInfo.InvariantCulture);

    private static Vector3 Vec(XElement e, string name)
    {
        var v = OniSplitXml.Floats(e.Element(name)!.Value);
        return new Vector3(v[0], v[1], v[2]);
    }

    private static void Header(XElement x, Vector3 position, Vector3 rotation)
    {
        var header = x.Element("Header")!;
        AssertNear(Vec(header, "Position"), position, 1e-4f);
        AssertNear(Vec(header, "Rotation"), rotation, 1e-4f);
    }

    /// <summary>OniSplit writes flags as names, or as a number when some bits have no name.</summary>
    private static uint Flags(XElement osd, string type)
    {
        string text = osd.Element("Flags")!.Value.Trim();
        if (text.Length == 0) return 0;
        if (uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint number)) return number;
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Aggregate(0u, (bits, name) => bits | FlagNames[type][name]);
    }

    private static ObjectEvent[] Events(XElement osd) => osd.Element("Events")!.Elements().Select(e => e.Name.LocalName switch
    {
        "Script" => new ObjectEvent(ObjectEventType.Script, e.Attribute("Function")!.Value, 0),
        "DeactivateAlaram" => new ObjectEvent(ObjectEventType.DeactivateAlarm, null, int.Parse(e.Attribute("TargetId")!.Value)),
        var name => new ObjectEvent(Enum.Parse<ObjectEventType>(name), null, int.Parse(e.Attribute("TargetId")!.Value)),
    }).ToArray();

    private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance) =>
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");
}
