using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Object animations, films, the object array, environment particles, the object → quads map and the object classes of
/// levels 1 and 2 against docs/formats/level-objects.md and cutscenes.md (test oracles) and OniSplit.
/// </summary>
public class LevelObjectsRealDataTests
{
    private static IEnumerable<(string Set, LevelObjects Objects)> Load(int level)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(level);
            yield return (set, LevelObjectsLoader.Load(files, new OniNextgen.Formats.Domain.LoadOptions { Strict = true }));
        }
    }

    private static void Near(Vector3 expected, Vector3 actual, float tolerance = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_cameras()
    {
        foreach (var (_, objects) in Load(1))
        {
            var cam4 = objects.Animations["Cam4"];
            Assert.Equal((345, 70, 344), (cam4.FrameCount, cam4.Data.Keys.Count, cam4.Data.Keys[^1].Frame));
            var first = cam4.Camera(0);
            Near(new Vector3(-548.857f, 104.287f, -653.832f), first.Location);
            Near(new Vector3(0.5519f, 0.5592f, -0.6187f), first.View);
            Near(new Vector3(-0.372f, 0.829f, 0.417f), first.Up);
            var last = cam4.Camera(344);
            Near(new Vector3(-552.214f, 102.919f, -650.444f), last.Location);
            Near(new Vector3(0.6917f, 0.2588f, -0.6742f), last.View);

            var griffin = objects.Animations["GriffinCam"];
            Assert.Equal((29, 6), (griffin.FrameCount, griffin.Data.Keys.Count));
            Near(new Vector3(645.739f, -245.029f, 482.302f), griffin.Camera(0).Location);
            Near(new Vector3(0.4743f, 0.0052f, -0.8804f), griffin.Camera(0).View);

            var foot = objects.Animations["KonCamFoot01"];
            Assert.Equal((18, 4), (foot.FrameCount, foot.Data.Keys.Count));
            Near(new Vector3(-1123.922f, -338.122f, -122.252f), foot.Camera(0).Location);
            Near(new Vector3(0.2205f, 0.229f, -0.9481f), foot.Camera(0).View);

            var outro = objects.Animations["OutroCam01"];
            Assert.Equal((261, 53), (outro.FrameCount, outro.Data.Keys.Count));
            Assert.Equal(77, objects.Animations.Count);
            Assert.Equal(32, objects.Animations.Keys.Count(k => k.Contains("Cam")));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_films()
    {
        foreach (var (_, objects) in Load(1))
        {
            var set = objects.Films["KonokoSet"];
            Near(new Vector3(-541.822f, 159, -683.133f), set.Position);
            Assert.Equal((3.20018649f, 3.16893649f, 0f, 0.1953125f), (set.Facing, set.DesiredFacing, set.AimLeftRight, set.AimUpDown));
            Assert.Equal((26, 1), (set.FrameCount, set.Keys.Count));
            Assert.Equal(new FilmKey(0, 0, FilmButtons.None, 0), set.Keys[0]);

            var walk = objects.Films["OutroKonokoWalk"];
            Assert.Equal((223, 42, 179), (walk.FrameCount, walk.Keys.Count, walk.Keys[^1].Frame));
            Assert.Equal(new FilmKey(0, 0.25f, (FilmButtons)0x100200000UL, 83), walk.Keys[3]);
            Assert.Equal(FilmButtons.Forward | FilmButtons.Walk, walk.Keys[3].Keys);

            Assert.Equal(16, objects.Films.Count);
            Assert.All(objects.Films.Values, f =>
            {
                Assert.Equal(0, f.Keys[0].Frame);
                Assert.True(f.Keys[^1].Frame <= f.FrameCount);
                Assert.True(f.Keys.Zip(f.Keys.Skip(1)).All(p => p.First.Frame < p.Second.Frame));
                Assert.Null(f.Special1);
            });
            Assert.False(objects.Films.ContainsKey("alarm1"));
            Assert.False(objects.Films.ContainsKey("alarm2"));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2_cameras_and_films()
    {
        foreach (var (_, objects) in Load(2))
        {
            var alarm = objects.Animations["IntroCamAlarm"];
            Assert.Equal((296, 60), (alarm.FrameCount, alarm.Data.Keys.Count));
            var intro = objects.Films["IntroKonoko01"];
            Assert.Equal((767, 209), (intro.FrameCount, intro.Keys.Count));
            Near(new Vector3(282.5f, -1.0f, -49.6f), intro.Position, 0.05f);
            Assert.Equal(4.706f, intro.Facing, 3);
            Assert.Equal("TRAMSTRIKEstartle_rt", objects.Films["IntroStriker01"].Special1);
            Assert.Equal((25, 95), (objects.Films.Count, objects.Animations.Count));
            Assert.False(objects.Films.ContainsKey("pod2alarm1"));
            Assert.False(objects.Films.ContainsKey("pod2alarm2"));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Film_and_oban_counts_over_all_files()
    {
        var counts = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int films = 0, obans = 0;
            foreach (int n in data.LevelNumbers.Prepend(0))
            {
                using var files = data.OpenFiles(n);
                foreach (var d in files.Level.Instances.Where(d => !d.IsPlaceholder))
                {
                    if (d.Tag == Film.Id) films++;
                    if (d.Tag == Oban.Id) obans++;
                }
            }
            counts.Add($"{set} {films} {obans}");
        }
        Assert.Equal(new[] { "ae 326 1109", "vanilla 326 1105" }, counts);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Door_animations_open_at_frame_50()
    {
        var travel = new Dictionary<string, (float Distance, int Axis)>
        {
            ["small_anim"] = (29.483f, 0), ["HA_small2_anim"] = (14.480f, 0), ["med01_anim"] = (21.752f, 0),
            ["med_anim"] = (42.0f, 1), ["4_anim"] = (48.0f, 1), ["no_2_anim"] = (32.267f, 1), ["MP_sgl03_anim"] = (26.525f, 1),
            ["MP_frontanim"] = (12.785f, 0), ["PW2_big01_anim"] = (45.812f, 1),
        };
        foreach (var level in new[] { 1, 2 })
            foreach (var (_, objects) in Load(level))
                foreach (var door in objects.Doors)
                {
                    var a = door.Class!.Animation!;
                    Assert.Equal((101, 50, 21, true), (a.FrameCount, a.HalfStopFrame, a.Data.Keys.Count, a.Local));
                    var (distance, axis) = travel[a.Name];
                    var key = a.Data.Keys.Single(k => k.Frame == 50).Translation;
                    Assert.Equal(distance, axis == 0 ? key.X : key.Y, 3);
                    string sound = door.Object.ClassName == "no_2" ? "door3_shrt" : "door2_shrt";   // no_2: level-objects.md §2.2 said door2
                    Assert.Equal((sound, sound, 0.5f), (door.Class.OpenSound, door.Class.CloseSound, door.Class.AiSoundAttenuation));
                }
        foreach (var (_, objects) in Load(1))
        {
            var small = objects.Doors.First(d => d.Class!.Animation!.Name == "small_anim").Class!.Animation!;
            Assert.Equal(14.741f, small.Data.Keys.Single(k => k.Frame == 25).Translation.X, 3);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Door_panels_rise_or_slide_in_the_world()
    {
        // The Local conversion composed with the panel's OBOA transform: the "up" classes rise straight up, the others
        // slide horizontally along the doorway (level-objects.md, open question 1).
        var rising = new[] { "wh_door2up", "wh_door4", "no_2", "MP_sgl03", "MP_sgl01" };
        foreach (var level in new[] { 1, 2 })
            foreach (var (_, objects) in Load(level))
                foreach (var door in objects.Doors)
                {
                    var a = door.Class!.Animation!;
                    float travel = a.Data.Keys.Single(k => k.Frame == 50).Translation.Length();
                    foreach (var panel in new[] { door.Panel, door.SecondPanel }.OfType<SceneryObject>())
                    {
                        var move = a.PoseIn(panel.Transform, 50).Translation - a.PoseIn(panel.Transform, 0).Translation;
                        if (rising.Contains(door.Object.ClassName))
                            Near(new Vector3(0, travel, 0), move, 0.01f);
                        else
                        {
                            Assert.Equal(0f, move.Y, 2);
                            Assert.Equal(travel, new Vector2(move.X, move.Z).Length(), 2);
                        }
                    }
                }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Object_array_particles_and_quad_map()
    {
        foreach (var (level, panels, animated, empty, envp, onoa) in new[] { (1, 131, 17, 32, 58, 486), (2, 29, 8, 32, 33, 242) })
            foreach (var (_, objects) in Load(level))
            {
                var slots = objects.ObjectSlots;
                Assert.Equal(panels + animated + empty, slots.Count);
                Assert.Equal(panels, slots.Count(s => s.InUse && s.Physics == 0));
                Assert.Equal(animated, objects.Scenery.Count);
                Assert.Equal(empty, slots.Count(s => s.Flags == SceneryFlags.None));
                Assert.All(objects.Scenery, s => Assert.NotNull(s.Animation));
                Assert.All(slots.Where(s => s.InUse), s => Assert.NotEmpty(s.Geometry));
                Assert.Equal(envp, objects.EnvParticles.Count);
                Assert.Equal(onoa, objects.ObjectQuads.Count);
                Assert.Empty(objects.Issues);
                Assert.All(objects.Doors, d => Assert.NotNull(d.Panel));
                Assert.All(objects.Doors, d => Assert.Equal(d.Object.Flags.HasFlag(DoorFlags.DoubleDoor), d.SecondPanel is not null));
                Assert.Equal(objects.Records.Flags.Count, objects.Flags.Count);
            }

        foreach (var (_, objects) in Load(1))
        {
            var door1 = objects.Doors.Single(d => d.Object.DoorId == 1);
            Assert.Equal(("object_door_1", 31976), (door1.Panel!.Name, door1.Panel.DoorFrameQuad));
            Assert.Equal(("object_door_4097", 0), (door1.SecondPanel!.Name, door1.SecondPanel.DoorFrameQuad));
            Near(new Vector3(-644.5f, 16.51f, -753), door1.Panel.Transform.Translation, 0.02f);
            Near(new Vector3(-659.5f, 16.51f, -753), door1.SecondPanel.Transform.Translation, 0.02f);
            Assert.Equal(("locklight", "lock1_locklight01"), (objects.EnvParticles[0].ClassName, objects.EnvParticles[0].Tag));
            Assert.Equal("locklight:27 locklight2:14 emlight:17", string.Join(" ", objects.EnvParticles.GroupBy(p => p.ClassName)
                .Select(g => $"{g.Key}:{g.Count()}")));
            Assert.Equal("emlight01", objects.EnvParticles.First(p => p.ClassName == "emlight").Tag);
            var cab = objects.ObjectSlots.Single(s => s.Name == "object_truckcab");
            Assert.Equal(new[] { "headlight01", "headlight01" }, cab.Particles.Select(p => p.ClassName));
            // 486 = 364 furniture + 97 doors + 21 consoles + 3 triggers + one entry of type 255 (no object).
            Assert.Equal("5:364 3:97 15:21 13:3 255:1", string.Join(" ", objects.ObjectQuads.GroupBy(q => q.ObjectType)
                .OrderByDescending(g => g.Count()).Select(g => $"{g.Key}:{g.Count()}")));
            Assert.Equal(786, objects.ObjectQuads.Where(q => q.ObjectType == 3).Sum(q => q.Quads.Length));
            Assert.Equal(1172, objects.ObjectQuads.Where(q => q.ObjectType == 15).Sum(q => q.Quads.Length));
            Assert.Equal(new[] { 20, 101, 102, 103, 104, 105, 106, 107, 108, 109, 201, 202, 203, 204, 205, 206, 207 },
                objects.Scenery.Select(s => s.ScriptId).OrderBy(i => i));
        }
        foreach (var (_, objects) in Load(2))
        {
            Assert.Equal(Enumerable.Range(1201, 8), objects.Scenery.Select(s => s.ScriptId).OrderBy(i => i));
            Assert.Equal(6, objects.Scenery.Count(s => s.Flags.HasFlag(SceneryFlags.NoCollision)));
            Assert.Equal(218, objects.ObjectQuads.Where(q => q.ObjectType == 3).Sum(q => q.Quads.Length));
            Assert.Equal(958, objects.ObjectQuads.Where(q => q.ObjectType == 15).Sum(q => q.Quads.Length));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Consoles_and_laser_triggers_have_their_classes()
    {
        foreach (var (_, objects) in Load(1))
        {
            var c2 = objects.Consoles.Single(c => c.Object.ObjectId == 7380);
            Near(new Vector3(-465.157f, 61.726f, -462.594f), c2.Marker);
            Assert.True(MathF.Abs(0.0485f - c2.MarkerFacing) < 1e-3f, $"facing {c2.MarkerFacing}");
            Near(new Vector3(0.0545f, 11.7259f, 3.2277f), c2.Class!.ActionPosition, 1e-4f);
            Assert.Equal((Vector3.UnitZ, false), (c2.Class.ActionVector, c2.Class.AlarmPrompt));
            Assert.NotNull(c2.Class.Screen);
            Assert.Equal(new[] { "NONE", "NONE", "NONE" }, c2.Class.DefaultScreens);
            var alarm = objects.Consoles.Single(c => c.Object.ClassName == "console_alarm");
            Assert.True(alarm.Class!.AlarmPrompt);
            Assert.All(objects.Consoles, c => Assert.NotNull(c.Class));

            Assert.All(objects.LaserTriggers, t =>
            {
                var cls = t.Class!;
                Assert.Equal(("trigger_active", "trigger_hit"), (cls.ActiveSound, cls.HitSound));
                Assert.NotNull(cls.Beam);
                Assert.NotNull(cls.Emitter);
                Assert.NotNull(cls.Animation);
                Near(new Vector3(-1, 0, 0), cls.EmitterDirection);
            });
        }
        foreach (var (_, objects) in Load(2))
        {
            Assert.All(objects.Consoles, c => Assert.NotNull(c.Class));
            Assert.All(objects.LaserTriggers, t => Assert.NotNull(t.Class));
            Assert.All(objects.Doors, d => Assert.NotNull(d.Class?.Animation));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_level_1_film_and_oban_matches_OniSplit_xml()
    {
        foreach (var (set, objects) in Load(1))
        {
            string folder = Path.Combine(RealData.Reference!, set, "level1_Final", "xml");
            int compared = 0;
            foreach (var path in Directory.GetFiles(folder, "OBAN*.xml"))
            {
                var x = XDocument.Load(path).Root!.Element("OBAN")!;
                var a = objects.Animations[Path.GetFileNameWithoutExtension(path)["OBAN".Length..]].Data;
                Assert.Equal(Names(x.Element("Flags")!.Value), (uint)a.Flags);
                Floats(x.Element("InitialTransform")!.Value, Twelve(a.InitialTransform));
                Floats(x.Element("BaseTransform")!.Value, Twelve(a.BaseTransform));
                Assert.Equal((Int(x, "FrameLength"), Int(x, "FrameCount"), Int(x, "HalfStopFrame")), (a.FrameLength, a.FrameCount, a.HalfStopFrame));
                var keys = x.Element("KeyFrames")!.Elements().ToList();
                Assert.Equal(keys.Count, a.Keys.Count);
                for (int i = 0; i < keys.Count; i++)
                {
                    var k = a.Keys[i];
                    Floats(keys[i].Element("Rotation")!.Value, new[] { k.Rotation.X, k.Rotation.Y, k.Rotation.Z, k.Rotation.W });
                    Floats(keys[i].Element("Translation")!.Value, new[] { k.Translation.X, k.Translation.Y, k.Translation.Z });
                    Assert.Equal(Int(keys[i], "Time"), k.Frame);
                }
                compared++;
            }
            foreach (var path in Directory.GetFiles(folder, "FILM*.xml"))
            {
                var x = XDocument.Load(path).Root!.Element("FILM")!;
                var f = objects.Films[Path.GetFileNameWithoutExtension(path)["FILM".Length..]];
                Floats(x.Element("Position")!.Value, new[] { f.Position.X, f.Position.Y, f.Position.Z });
                Floats($"{x.Element("Facing")!.Value} {x.Element("DesiredFacing")!.Value} {x.Element("HeadFacing")!.Value} {x.Element("HeadPitch")!.Value}",
                    new[] { f.Facing, f.DesiredFacing, f.AimLeftRight, f.AimUpDown });
                Assert.Equal(Int(x, "FrameCount"), f.FrameCount);
                var links = x.Element("Animations")!.Elements().Select(e => e.Value).ToList();
                Assert.Equal((links[0], links[1]), (f.Special1 ?? "", f.Special2 ?? ""));
                var frames = x.Element("Frames")!.Elements().ToList();
                Assert.Equal(frames.Count, f.Keys.Count);
                for (int i = 0; i < frames.Count; i++)
                {
                    var k = f.Keys[i];
                    Floats(frames[i].Element("MouseDelta")!.Value, new[] { k.TurnUpDown, k.TurnLeftRight });
                    var keyNames = frames[i].Element("Keys")!.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    Assert.Equal(keyNames.Aggregate(FilmButtons.None, (b, n) => b | Enum.Parse<FilmButtons>(n)), k.Keys);
                    Assert.Equal(Int(frames[i], "Frame"), k.Frame);
                }
                compared++;
            }
            Assert.Equal(93, compared);
        }
    }

    private static int Int(XElement e, string name) => int.Parse(e.Element(name)!.Value, CultureInfo.InvariantCulture);

    private static uint Names(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Aggregate(0u, (bits, n) => bits | n switch
    {
        "NormalLoop" => 0x1u, "BackToBackLoop" => 0x2u, "RandomStartFrame" => 0x4u, "Autostart" => 0x8u, "ZAxisUp" => 0x10u,
        _ => throw new InvalidDataException(n),
    });

    private static float[] Twelve(Matrix4x4 m) =>
        new[] { m.M11, m.M12, m.M13, m.M21, m.M22, m.M23, m.M31, m.M32, m.M33, m.M41, m.M42, m.M43 };

    private static void Floats(string text, float[] actual)
    {
        var expected = OniSplitXml.Floats(text);
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
            Assert.True(MathF.Abs(expected[i] - actual[i]) <= 1e-4f * MathF.Max(1, MathF.Abs(expected[i])),
                $"value {i}: expected {expected[i]}, got {actual[i]}");
    }
}
