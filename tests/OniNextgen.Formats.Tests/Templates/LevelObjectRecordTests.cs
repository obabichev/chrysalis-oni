using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class LevelObjectRecordTests
{
    private static InstanceFile Level(Action<DatFileBuilder, RawBlob> add)
    {
        var b = new DatFileBuilder();
        var raw = new RawBlob();
        add(b, raw);
        return InstanceFile.Parse("level1_Final.dat", b.Build(), raw.ToRawFile("level1_Final.raw"));
    }

    private static ObjcObject Parsed(byte[] data) => Objc.Parse(PlacementPayloads.ObjectList(data), "test").Objects.Single();

    [Fact]
    public void Door_fields_sit_at_their_packed_offsets()
    {
        var bytes = LevelObjectPayloads.Door(7233, 1, "wh_door1dbl", new Vector3(-652, 0, -753),
            DoorFlags.InitialLocked | DoorFlags.InDoorFrame | DoorFlags.DoubleDoor, new Vector3(-652, 16.5f, -753), 900,
            "_door _wh_con5", "second");

        var door = LevelObjectReaders.ReadDoor(Parsed(bytes), "test");

        Assert.Equal(0, bytes.Length % 4);
        Assert.Equal((7233u, "wh_door1dbl", 1, 0, (DoorFlags)0x85), (door.ObjectId, door.ClassName, door.DoorId, door.KeyId, door.Flags));
        Assert.Equal(new Vector3(-652, 0, -753), door.Position);
        Assert.Equal(new Vector3(0, 90, 0), door.Rotation);
        Assert.Equal(new Vector3(-652, 16.5f, -753), door.Center);
        Assert.Equal(900f, door.SquaredActivationRadius);
        Assert.Equal(("_door _wh_con5", "second"), (door.Texture1, door.Texture2));
        Assert.Empty(door.Events);
    }

    [Fact]
    public void Console_fields_and_events()
    {
        var bytes = LevelObjectPayloads.Console(7796, 6, "console_alarm", new Vector3(1, 2, 3), 182.5f,
            ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, "_con_INACTIVE", "_con_ALARM", "_con_ALARM_ON",
            new ObjectEvent(ObjectEventType.Script, "alarm_trig", 0), new ObjectEvent(ObjectEventType.ActivateAlarm, null, 4));

        var console = LevelObjectReaders.ReadConsole(Parsed(bytes), "test");

        Assert.Equal((7796u, "console_alarm", 6, (ConsoleFlags)0x48), (console.ObjectId, console.ClassName, console.ConsoleId, console.Flags));
        Assert.Equal(182.5f, console.Rotation.Y);
        Assert.Equal(("_con_INACTIVE", "_con_ALARM", "_con_ALARM_ON"), (console.InactiveScreen, console.ActiveScreen, console.UsedScreen));
        Assert.Equal(new[]
        {
            new ObjectEvent(ObjectEventType.Script, "alarm_trig", 0), new ObjectEvent(ObjectEventType.ActivateAlarm, null, 4),
        }, console.Events);
    }

    [Fact]
    public void Event_lists_of_every_type()
    {
        var events = Enum.GetValues<ObjectEventType>()
            .Select((t, i) => new ObjectEvent(t, t == ObjectEventType.Script ? "func_" + i : null,
                t is ObjectEventType.Script or ObjectEventType.None ? 0 : 100 + i))
            .ToArray();
        var data = new byte[3].Concat(LevelObjectPayloads.Events(events)).ToArray();

        var read = LevelObjectReaders.ReadEvents(data, 3, "test");

        Assert.Equal(events, read);
        Assert.Equal(2 + 2 * 12 + 32 + 10 * 2, data.Length - 3);
    }

    [Fact]
    public void An_event_list_that_overruns_or_has_an_unknown_type_throws()
    {
        var full = LevelObjectPayloads.Events(new ObjectEvent(ObjectEventType.Script, "f", 0));
        Assert.Contains("runs past", Assert.Throws<OniFormatException>(() => LevelObjectReaders.ReadEvents(full[..^1], 0, "t")).Message);

        var unknown = new byte[] { 1, 0, 12, 0, 5, 0 };
        Assert.Contains("unknown type 12", Assert.Throws<OniFormatException>(() => LevelObjectReaders.ReadEvents(unknown, 0, "t")).Message);
    }

    [Fact]
    public void Trigger_volume_fields()
    {
        var bytes = LevelObjectPayloads.TriggerVolume(7383, 4, "intro_enemies_tv", new Vector3(-194.27f, 0, -668.19f),
            new Vector3(21, 86, 31), TriggerVolumeFlags.EntryOnce | TriggerVolumeFlags.PlayerOnly, entry: "intro_enemies",
            inside: "in", exit: "out", teamMask: 0xFFFFFF01, parentId: 24);

        var volume = LevelObjectReaders.ReadTriggerVolume(Parsed(bytes), "test");

        Assert.Equal(352, bytes.Length);
        Assert.Equal((7383u, "intro_enemies_tv", "intro_enemies", "in", "out"),
            (volume.ObjectId, volume.Name, volume.Entry, volume.Inside, volume.Exit));
        Assert.Equal((0xFFFFFF01u, 4, 24, (TriggerVolumeFlags)0x81), (volume.TeamMask, volume.VolumeId, volume.ParentId, volume.Flags));
        Assert.Equal(new Vector3(-194.27f, 0, -668.19f), volume.Corner);
        Assert.Equal(new Vector3(21, 86, 31), volume.Size);
    }

    [Fact]
    public void Flag_fields_and_facing()
    {
        var bytes = LevelObjectPayloads.Flag(2700, 7023, new Vector3(-781.44f, -298f, -500.06f), 90, 0xFF00FF00, "Breakable");

        var flag = LevelObjectReaders.ReadFlag(Parsed(bytes), "test");

        Assert.Equal(172, bytes.Length);
        Assert.Equal((2700u, 7023, 0xFF00FF00u, "Breakable"), (flag.ObjectId, flag.FlagId, flag.Color, flag.Notes));
        Assert.Equal(MathF.PI / 2, flag.Facing, 6);
    }

    [Fact]
    public void Particle_flag_2_means_not_created_at_start()
    {
        var created = LevelObjectReaders.ReadParticle(Parsed(LevelObjectPayloads.Particle(1, "forcefield_e01", "forcefield1",
            new Vector3(5, 6, 7), 13, new Vector2(2, 3))), "test");
        var later = LevelObjectReaders.ReadParticle(Parsed(LevelObjectPayloads.Particle(2, "obj_marker", "obj_1", Vector3.Zero, 7)), "test");

        Assert.Equal(("forcefield_e01", "forcefield1", (ushort)13, new Vector2(2, 3)),
            (created.ClassName, created.Tag, created.Flags, created.DecalScale));
        Assert.Equal(new Vector3(90, 0, 0), created.Rotation);
        Assert.True(created.CreatedAtStart);
        Assert.False(later.CreatedAtStart);
    }

    [Fact]
    public void Furniture_laser_trigger_and_turret_fields()
    {
        var furn = LevelObjectPayloads.Object(LevelObjectReaders.Furniture, 7340, new Vector3(1, 2, 3), new Vector3(0, 0, 90), 116);
        Encoding.Latin1.GetBytes("DOORLIGHT").CopyTo(furn, 0x24);
        Encoding.Latin1.GetBytes("lock1").CopyTo(furn, 0x44);

        var trig = LevelObjectPayloads.Object(LevelObjectReaders.LaserTrigger, 8775, new Vector3(-1031.76f, -310, -444.97f), Vector3.Zero, 0x79)
            .Concat(LevelObjectPayloads.Events(new ObjectEvent(ObjectEventType.ActivateTurret, null, 20))).ToArray();
        Encoding.Latin1.GetBytes("trigger_long").CopyTo(trig, 0x24);
        var t = trig.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(t[0x63..], 3);
        BinaryPrimitives.WriteUInt16LittleEndian(t[0x65..], 0x28);
        BinaryPrimitives.WriteUInt32LittleEndian(t[0x67..], 0xFFFF0000);
        BinaryPrimitives.WriteSingleLittleEndian(t[0x6B..], 0.25f);
        BinaryPrimitives.WriteSingleLittleEndian(t[0x6F..], 0.5f);
        BinaryPrimitives.WriteUInt16LittleEndian(t[0x73..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(t[0x75..], 60);
        BinaryPrimitives.WriteUInt16LittleEndian(t[0x77..], 30);

        var turr = LevelObjectPayloads.Object(LevelObjectReaders.Turret, 9000, Vector3.Zero, Vector3.Zero, 144);
        Encoding.Latin1.GetBytes("turret_gun").CopyTo(turr, 0x24);
        BinaryPrimitives.WriteUInt16LittleEndian(turr.AsSpan(0x63), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(turr.AsSpan(0x65), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(turr.AsSpan(0x8B), 0x5);

        var f = LevelObjectReaders.ReadFurniture(Parsed(furn), "test");
        var l = LevelObjectReaders.ReadLaserTrigger(Parsed(trig), "test");
        var u = LevelObjectReaders.ReadTurret(Parsed(turr), "test");

        Assert.Equal((7340u, "DOORLIGHT", "lock1", new Vector3(0, 0, 90)), (f.ObjectId, f.ClassName, f.ParticleTag, f.Rotation));
        Assert.Equal(("trigger_long", 3, LaserTriggerFlags.InitiallyActive | LaserTriggerFlags.PingPong, 0xFFFF0000u),
            (l.ClassName, l.TriggerId, l.Flags, l.LaserColor));
        Assert.Equal((0.25f, 0.5f, 2, 60, 30), (l.StartPosition, l.Speed, l.EmitterCount, l.TimeOn, l.TimeOff));
        Assert.Equal(new[] { new ObjectEvent(ObjectEventType.ActivateTurret, null, 20) }, l.Events);
        Assert.Equal(("turret_gun", 20, (ushort)2, 5u), (u.ClassName, u.TurretId, u.Flags, u.TeamMask));
    }

    [Fact]
    public void A_truncated_record_is_an_issue_and_the_others_still_read()
    {
        var good = LevelObjectPayloads.Door(1, 1, "a", Vector3.Zero, DoorFlags.None, Vector3.Zero);
        var shortDoor = LevelObjectPayloads.Door(2, 2, "b", Vector3.Zero, DoorFlags.None, Vector3.Zero)[..0x80];
        var badEvents = LevelObjectPayloads.Console(3, 3, "c", Vector3.Zero, 0, ConsoleFlags.None, "", "", "",
            new ObjectEvent(ObjectEventType.Script, "f", 0));
        BinaryPrimitives.WriteUInt16LittleEndian(badEvents.AsSpan(0x124), 9);   // nine events in a one-event record
        var level = Level((b, raw) =>
        {
            PlacementPayloads.AddObjects(b, raw, LevelObjectLists.DoorBinaryName, good, shortDoor,
                LevelObjectPayloads.Door(4, 4, "d", Vector3.Zero, DoorFlags.Manual, Vector3.Zero));
            PlacementPayloads.AddObjects(b, raw, LevelObjectLists.ConsoleBinaryName, badEvents);
        });

        var records = LevelObjectLists.Read(level);

        Assert.Equal(new[] { 1, 4 }, records.Doors.Select(d => d.DoorId));
        Assert.Empty(records.Consoles);
        Assert.Equal(2, records.Issues.Count);
        Assert.Contains("DOOR object 2 has 128 bytes", records.Issues[0].Message);
        Assert.Contains("runs past", records.Issues[1].Message);
    }

    [Fact]
    public void Lists_are_read_by_their_binary_names_and_missing_ones_are_empty()
    {
        var level = Level((b, raw) =>
        {
            PlacementPayloads.AddObjects(b, raw, LevelObjectLists.TriggerVolumeBinaryName,
                LevelObjectPayloads.TriggerVolume(10, 1, "tv1", Vector3.Zero, Vector3.One, TriggerVolumeFlags.None));
            PlacementPayloads.AddObjects(b, raw, LevelObjectLists.FlagBinaryName,
                LevelObjectPayloads.Flag(11, 5, Vector3.Zero, 0), LevelObjectPayloads.Flag(12, 6, Vector3.Zero, 0));
            PlacementPayloads.AddObjects(b, raw, LevelObjectLists.ParticleBinaryName,
                LevelObjectPayloads.Particle(13, "c", "t", Vector3.Zero, 4));
        });

        var records = LevelObjectLists.Read(level);

        Assert.Equal("tv1", records.TriggerVolumes.Single().Name);
        Assert.Equal(new[] { 5, 6 }, records.Flags.Select(f => f.FlagId));
        Assert.Single(records.Particles);
        Assert.Empty(records.Doors);
        Assert.Empty(records.Furniture);
        Assert.Empty(records.LaserTriggers);
        Assert.Empty(records.Turrets);
        Assert.Empty(records.Issues);
        Assert.Empty(LevelObjectRecords.Empty.Doors);
    }

    /// <summary>A DOOR class (128 bytes, level-objects.md §2.2) with the given AI-noise fields and no animation.</summary>
    private static byte[] DoorClassPayload(float muffle, uint allow, uint aiType, float aiRadius) =>
        new PayloadWriter().At(0x14).Single(muffle).UInt32(allow).UInt32(aiType).Single(aiRadius)
            .FixedString("door2_shrt", 32).FixedString("door3_shrt", 32).At(0x80).ToArray();

    [Fact]
    public void Door_class_ai_sound_fields_decode()
    {
        var b = new DatFileBuilder();
        b.Add("DOOR", "DOORswing", DoorClassPayload(0.5f, 2, 1, 100));
        b.Add("DOOR", "DOORplain", DoorClassPayload(0.5f, 2, uint.MaxValue, 100));
        b.Add("DOOR", "DOORshout", DoorClassPayload(0, 1, uint.MaxValue, 0));
        b.Add("DOOR", "DOORsealed", DoorClassPayload(1, 3, uint.MaxValue, 0));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build());
        var files = new LevelFiles(file, file);

        var swing = ObjectClasses.Door(files, "swing")!;
        var plain = ObjectClasses.Door(files, "plain")!;
        var shout = ObjectClasses.Door(files, "shout")!;
        var sealedDoor = ObjectClasses.Door(files, "sealed")!;

        Assert.Equal((AiSoundType.Interesting, 100f, DoorSoundAllow.Gunfire, 0.5f),
            ((AiSoundType)swing.AiSoundType!, swing.AiSoundRadius, swing.AiSoundAllow, swing.AiSoundAttenuation));
        Assert.Equal(("door2_shrt", "door3_shrt"), (swing.OpenSound, swing.CloseSound));
        Assert.Null(plain.AiSoundType);
        Assert.Equal(new[] { AiSoundType.Gunshot }, Enum.GetValues<AiSoundType>().Where(swing.Passes));
        Assert.Equal(new[] { AiSoundType.Danger, AiSoundType.Melee, AiSoundType.Gunshot }, Enum.GetValues<AiSoundType>().Where(shout.Passes));
        Assert.DoesNotContain(Enum.GetValues<AiSoundType>(), sealedDoor.Passes);
        Assert.True(Enum.GetValues<AiSoundType>().All((swing with { AiSoundAllow = DoorSoundAllow.All }).Passes));
        Assert.Equal((2f, 1f), (swing.AiSoundDistanceFactor!.Value, shout.AiSoundDistanceFactor!.Value));
        Assert.Null(sealedDoor.AiSoundDistanceFactor);
    }
}
