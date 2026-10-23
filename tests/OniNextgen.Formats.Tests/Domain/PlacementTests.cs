using System.Numerics;
using System.Text;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Tests.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class PlacementTests
{
    private static readonly CharSpec Player = new(3860, "konoko_generic", "char_0", new Vector3(-543.22f, 159, -630.1f), 90,
        CharacterFlags.IsPlayer, CharacterTeam.Konoko);
    private static readonly CharSpec Guard = new(7364, "guard", "IntroGuard", new Vector3(10, 0, 20), 270,
        CharacterFlags.NotInitiallyPresent);
    private static readonly CharSpec Ghost = new(7400, "striker_easy_1", "ghost", new Vector3(0, 0, 0), 0,
        CharacterFlags.NotInitiallyPresent);

    [Fact]
    public void Objc_lists_objects_with_their_header_fields()
    {
        var door = new byte[0x40];
        BitConverter.GetBytes(Tag.Parse("DOOR").Value).CopyTo(door, 0);
        BitConverter.GetBytes(77u).CopyTo(door, 4);

        var list = Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Player), door), "t");

        Assert.Equal(39u, list.Version);
        Assert.Equal(new[] { "CHAR", "DOOR" }, list.Objects.Select(o => o.Type.ToString()));
        Assert.Equal(new Vector3(-543.22f, 159, -630.1f), list.Objects[0].Position);
        Assert.Equal(new Vector3(180, 90, 180), list.Objects[0].Rotation);
        Assert.Equal(77u, list.Objects[1].Id);
    }

    [Fact]
    public void Malformed_object_lists_are_format_errors()
    {
        var good = PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Player));
        Assert.Contains("not an OBJC", Assert.Throws<OniFormatException>(() => Objc.Parse(new byte[16], "t")).Message);
        Assert.Contains("exceeds the data", Assert.Throws<OniFormatException>(() => Objc.Parse(good[..^4], "t")).Message);
        var unterminated = good[..^4];
        BitConverter.GetBytes(unterminated.Length - 8).CopyTo(unterminated, 4);
        Assert.Contains("no terminator", Assert.Throws<OniFormatException>(() => Objc.Parse(unterminated, "t")).Message);
        var oversized = (byte[])good.Clone();
        BitConverter.GetBytes(5000).CopyTo(oversized, 0x0C);
        Assert.Contains("size 5000 does not fit", Assert.Throws<OniFormatException>(() => Objc.Parse(oversized, "t")).Message);
    }

    [Fact]
    public void Char_objects_decode_every_field()
    {
        var o = Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Guard)), "t").Objects[0];

        var c = CharObjects.Read(o, "t");

        Assert.Equal((7364u, 1u), (c.Id, c.EditorFlags));
        Assert.Equal(CharacterFlags.NotInitiallyPresent, c.Flags);
        Assert.Equal(("guard", "IntroGuard", "w1_tap"), (c.ClassName, c.Name, c.Weapon));
        Assert.Equal(new[] { "", "you_lose", "", "", "", "", "", "" }, c.Scripts);
        Assert.Equal((50, CharacterJob.Patrol, (short)4), (c.AdditionalHealth, c.Job, c.PatrolPath));
        Assert.Equal(((short)-1, (short)2, (short)-1), (c.CombatId, c.MeleeId, c.NeutralId));
        Assert.Equal(new ushort[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, c.Inventory);
        Assert.Equal((CharacterTeam.Syndicate, 100u, 5u), (c.Team, c.AmmoPercentage, c.AlarmGroups));
        Assert.Equal(new[] { CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Lull, CharacterAlert.Lull }, c.Alert);
        Assert.Equal(CharacterPursuit.Look, c.Pursuit[0]);
        Assert.Equal(CharacterLostBehavior.KeepLooking, c.LostContact);
    }

    [Fact]
    public void Placements_keep_only_the_facing_about_Y()
    {
        var p = CharacterPlacement.From(CharObjects.Read(
            Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Player)), "t").Objects[0], "t"));

        Assert.Equal(90, p.FacingDegrees);
        Assert.True(p.IsPlayer);
        Assert.True(p.InitiallyPresent);
        Assert.True(Vector3.Distance(new Vector3(1, 0, 0), p.Forward) < 1e-6f);
        var zero = p with { FacingDegrees = 0 };
        Assert.True(Vector3.Distance(Vector3.UnitZ, zero.Forward) < 1e-6f);
    }

    [Fact]
    public void Placements_keep_the_script_fields_inventory_and_drops()
    {
        var data = PlacementPayloads.CharObject(Guard with
        {
            Flags = CharacterFlags.NotInitiallyPresent | CharacterFlags.HasLSI | CharacterFlags.CanSpawnMultiple
                | CharacterFlags.Unkillable | CharacterFlags.Spawned,
        });
        Array.Clear(data, 0xC8, 8 * 32);
        Encoding.Latin1.GetBytes("regen1").CopyTo(data, 0xC8 + 32);          // die
        Encoding.Latin1.GetBytes("hurt_dummy1").CopyTo(data, 0xC8 + 4 * 32);  // hurt
        ushort[] inventory = { 3, 1, 0, 2, 4, 1, 1, 0, 0, 1 };                // use/drop: clips, cells, hypos, shield, cloak
        for (int i = 0; i < inventory.Length; i++) BitConverter.GetBytes(inventory[i]).CopyTo(data, 0x1D8 + i * 2);

        var p = CharacterPlacement.From(CharObjects.Read(Objc.Parse(PlacementPayloads.ObjectList(data), "t").Objects[0], "t"));

        Assert.Equal(new CharacterScripts("", "regen1", "", "", "hurt_dummy1", "", "", ""), p.Scripts);
        Assert.Equal((CharacterJob.Patrol, 4, -1, 2, -1), (p.Job, p.PatrolId, p.CombatId, p.MeleeId, p.NeutralId));
        Assert.Equal((3, 0, 4, 1, 0), (p.SpareClips, p.SpareCells, p.SpareHypos, p.Shield, p.Cloak));
        Assert.Equal(new CharacterDrops(1, 2, 1, 0, 1), p.Drops);
        Assert.Equal((true, true, true), (p.HasLsi, p.CanSpawnMultiple, p.Unkillable));
        Assert.False(p.InitiallyPresent);
    }

    [Fact]
    public void Placements_without_script_fields_have_none()
    {
        var p = new CharacterPlacement(1, "c", "n", "", Vector3.Zero, 0, CharacterFlags.None, CharacterTeam.Konoko);

        Assert.Equal(CharacterScripts.None, p.Scripts);
        Assert.Equal((-1, -1, -1, false), (p.CombatId, p.MeleeId, p.NeutralId, p.HasLsi));
    }

    [Fact]
    public void Placement_carries_alert_pursuit_alarm_groups_and_lost_contact()
    {
        var spec = Guard with
        {
            Flags = CharacterFlags.NonCombatant | CharacterFlags.Omniscient,
            Alert = new[] { CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Medium, CharacterAlert.High },
            AlarmGroups = 0x6002,
            Pursuit = new[] { CharacterPursuit.Hunt, CharacterPursuit.Look, CharacterPursuit.GoTo, CharacterPursuit.Glance },
            LostContact = CharacterLostBehavior.FindAlarm,
        };

        var p = CharacterPlacement.From(CharObjects.Read(
            Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(spec)), "t").Objects[0], "t"));

        Assert.Equal(spec.Alert, p.Alert);
        Assert.Equal((CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Medium, CharacterAlert.High),
            (p.InitialAlert, p.MinimumAlert, p.JobStartAlert, p.InvestigateAlert));
        Assert.Equal(0x6002u, p.AlarmGroups);
        Assert.Equal(spec.Pursuit, p.Pursuit);
        Assert.Equal(CharacterLostBehavior.FindAlarm, p.LostContact);
        Assert.Equal((true, true), (p.NonCombatant, p.Omniscient));
    }

    [Fact]
    public void Placement_defaults_are_the_original_defaults()
    {
        var p = new CharacterPlacement(1, "c", "n", "", Vector3.Zero, 0, CharacterFlags.None, CharacterTeam.Syndicate);

        Assert.Equal(new[] { CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Medium }, p.Alert);
        Assert.Equal(new[] { CharacterPursuit.Look, CharacterPursuit.Forget, CharacterPursuit.Look, CharacterPursuit.Look }, p.Pursuit);
        Assert.Equal((0u, CharacterLostBehavior.ReturnToJob), (p.AlarmGroups, p.LostContact));
        Assert.Equal((false, false), (p.NonCombatant, p.Omniscient));
    }

    [Fact]
    public void Alarm_group_bit_is_one_shifted_by_the_group()
    {
        var p = new CharacterPlacement(1, "c", "n", "", Vector3.Zero, 0, CharacterFlags.None, CharacterTeam.Syndicate)
        {
            AlarmGroups = 16 | 0x8000_0000,
        };

        Assert.True(p.InAlarmGroup(4));
        Assert.True(p.InAlarmGroup(31));
        Assert.Equal(new[] { 4, 31 }, Enumerable.Range(-2, 40).Where(p.InAlarmGroup));
    }

    /// <summary>
    /// A level file with an ONLV linking an AISA (two setups) and a CRSA (3 slots, 1 pre-placed), a PATR list (two paths
    /// sharing a patrol id, one unreadable) and a NEUT list.
    /// </summary>
    private static InstanceFile ScriptCharacterLevel()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int muro = b.AddPlaceholder("ONCC", "ONCCmuro_generic");
        int tap = b.AddPlaceholder("ONWC", "ONWCw1_tap");

        var aisa = new PayloadWriter().At(0x1E).UInt16(2);
        void Setup(int k, short scriptId, short flagId, CharacterTeam team, string die, int weapon, short ammo)
        {
            int at = 0x20 + k * ScriptCharacterReaders.LegacySetupSize;
            aisa.At(at).FixedString("", 32).Int16(scriptId).Int16(flagId).UInt16(1).UInt16((ushort)team).Int32(Link.Encode(muro))
                .At(at + 0x50 + 32).FixedString(die, 32)
                .At(at + 0x150).Int32(weapon < 0 ? 0 : Link.Encode(weapon)).Int16(ammo)
                .At(at + ScriptCharacterReaders.LegacySetupSize);
        }
        Setup(0, 1050, 7, CharacterTeam.Syndicate, "muro_die", tap, 50);
        Setup(1, 1051, 8, CharacterTeam.TCTF, "", -1, 0);
        int aisaIndex = b.Add("AISA", "AISAlevel1_scripts", aisa.ToArray());

        var crsa = new PayloadWriter().At(0x14).Int32(1).Int32(1).Int32(3).FixedString("corpse.dat", 160).Int32(Link.Encode(muro));
        for (int bone = 0; bone < ScriptCharacterReaders.CorpseBones; bone++)
            crsa.Vector3(1, 0, 0).Vector3(0, 1, 0).Vector3(0, 0, 1).Vector3(10 + bone, 20, 30);
        int crsaIndex = b.Add("CRSA", null, crsa.At(0x20 + 3 * ScriptCharacterReaders.CorpseSize).ToArray());

        b.Add("ONLV", "ONLVTest", new PayloadWriter().At(0x08).FixedString("Test", 64)
            .At(0x64).Int32(Link.Encode(aisaIndex)).At(0x300).Int32(Link.Encode(crsaIndex)).ToArray());

        var guard = PatrolPathTests.Point(PathPointType.Guard, BitConverter.GetBytes((short)600), BitConverter.GetBytes((short)40),
            BitConverter.GetBytes(60f));
        PlacementPayloads.AddObjects(b, raw, LevelCharacterDataLoader.PathBinaryName,
            PatrolPathTests.Patr(9000, "path_a", 1, true, guard, 1),
            PatrolPathTests.Patr(9001, "path_b", 1, false, PatrolPathTests.Point(PathPointType.Loop), 1),
            PatrolPathTests.Patr(9002, "broken", 2, false, BitConverter.GetBytes(99), 1));
        PlacementPayloads.AddObjects(b, raw, LevelCharacterDataLoader.NeutralBinaryName,
            NeutralTests.Neut(9100, "Talk", 18, NeutralFlags.Uninterruptible, "gotoconsole", new NeutralLine(0, 202, 0, "line")));
        return InstanceFile.Parse("level1_Final.dat", b.Build(), raw.ToRawFile("level1_Final.raw"));
    }

    [Fact]
    public void Legacy_setups_and_corpses_are_read_through_the_level_descriptor()
    {
        using var level = ScriptCharacterLevel();
        using var files = new LevelFiles(level, level);

        var data = LevelCharacterDataLoader.Load(files);

        var muro = data.LegacySetups[1050];
        Assert.Equal(("", 1050, 7, (ushort)1, CharacterTeam.Syndicate), (muro.Name, muro.ScriptId, muro.FlagId, muro.Flags, muro.Team));
        Assert.Equal(("muro_generic", "muro_die", "w1_tap", 50), (muro.ClassName, muro.Scripts.Die, muro.Weapon, muro.Ammo));
        Assert.Equal(("", CharacterTeam.TCTF), (data.LegacySetups[1051].Weapon, data.LegacySetups[1051].Team));

        Assert.Equal((3, 2), (data.Corpses.Slots, data.Corpses.Dynamic));
        var corpse = Assert.Single(data.Corpses.Placed);
        Assert.Equal(("muro_generic", "corpse.dat", new Vector3(10, 20, 30)), (corpse.ClassName, corpse.Name, corpse.Position));
        Assert.Equal(ScriptCharacterReaders.CorpseBones, corpse.BonePose!.Length);
        Assert.Equal(new Vector3(28, 20, 30), corpse.BonePose[18].Translation);
    }

    [Fact]
    public void Paths_and_neutrals_are_indexed_and_bad_or_duplicate_records_are_issues()
    {
        using var level = ScriptCharacterLevel();
        using var files = new LevelFiles(level, level);

        var data = LevelCharacterDataLoader.Load(files);

        Assert.Equal(new[] { "path_a", "path_b" }, data.PathsByName.Keys.OrderBy(k => k));
        Assert.Equal("path_a", data.PathsById[1].Name);
        Assert.Equal("gotoconsole", data.Neutrals[18].AfterTalk);
        Assert.Equal(2, data.Issues.Count);
        Assert.Contains(data.Issues, i => i.Message.Contains("unknown type 99"));
        Assert.Contains(data.Issues, i => i.Message.Contains("duplicate patrol id 1"));
        Assert.Throws<OniFormatException>(() => LevelCharacterDataLoader.Load(files, new LoadOptions { Strict = true }));
        Assert.Empty(LevelCharacterData.Empty.PathsByName);
        Assert.Equal(0, LevelCharacterData.Empty.Corpses.Slots);
    }

    private static TempDir LevelWithPlacements(params CharSpec[] characters)
    {
        var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw, characters));
        return dir;
    }

    [Fact]
    public void PlacementLoader_reads_the_character_list_of_a_level()
    {
        using var dir = LevelWithPlacements(Player, Guard);
        using var data = GameData.Open(dir.Path);
        using var files = data.OpenLevel(1);

        var placements = PlacementLoader.Read(files.Level);

        Assert.Equal(new[] { "char_0", "IntroGuard" }, placements.Select(p => p.Name));
        Assert.False(placements[1].InitiallyPresent);
    }

    [Fact]
    public void A_level_without_characters_has_no_placements()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        using var files = data.OpenLevel(1);
        Assert.Empty(PlacementLoader.Read(files.Level));
    }

    [Fact]
    public void Level_characters_load_each_class_once_and_count_unresolved_classes()
    {
        using var dir = LevelWithPlacements(Player, Guard, Ghost, Guard with { Id = 7365, Name = "guard2" });
        using var data = GameData.Open(dir.Path);

        var level = LevelCharactersLoader.Load(data, 1, new LoadOptions { Strict = true });

        Assert.Equal(4, level.Placements.Count);
        Assert.Equal(new[] { "guard", "konoko_generic" }, level.Classes.Keys.OrderBy(k => k));
        Assert.Equal("TRAMKONOKOidle1", level.ClassOf(level.Placements[1])?.Idle?.Name);
        Assert.Equal(new[] { "ghost" }, level.Unresolved.Select(p => p.Name));
        Assert.Equal(new[] { "ONCCstriker_easy_1" }, level.UnresolvedPlaceholders);
        Assert.Empty(level.Issues);
    }

    [Fact]
    public void A_placed_class_that_fails_to_load_is_counted_in_lenient_mode_and_fatal_in_strict_mode()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) =>
        {
            b.Add("ONCC", "ONCCbroken", new byte[0x100]);   // too short to be a class
            PlacementPayloads.AddCharacters(b, raw, Player, Guard with { Id = 7366, ClassName = "broken", Name = "bad" });
        });
        using var data = GameData.Open(dir.Path);

        var level = LevelCharactersLoader.Load(data, 1);

        Assert.Equal(new[] { "konoko_generic" }, level.Classes.Keys);
        Assert.Equal(new[] { "bad" }, level.Unresolved.Select(p => p.Name));
        Assert.Contains(level.Issues, i => i.Message.Contains("ONCC") && i.Message.Contains("expected at least 0xC98"));
        Assert.Throws<OniFormatException>(() => LevelCharactersLoader.Load(data, 1, new LoadOptions { Strict = true }));
    }
    [Fact]
    public void A_truncated_character_list_is_an_issue_in_lenient_mode_and_fatal_in_strict_mode()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) =>
        {
            var block = PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Player))[..^4];   // OBJC cut short
            b.Add("BINA", PlacementLoader.CharacterBinaryName,
                new PayloadWriter().At(0x08).Int32(block.Length).UInt32(raw.Add(block)).At(0x20).ToArray());
        });
        using var data = GameData.Open(dir.Path);

        var level = LevelCharactersLoader.Load(data, 1);

        Assert.Empty(level.Placements);
        Assert.Empty(level.Classes);
        Assert.Contains(level.Issues, i => i.Message.Contains("BINA") && i.Message.Contains("exceeds the data"));
        Assert.Throws<OniFormatException>(() => LevelCharactersLoader.Load(data, 1, new LoadOptions { Strict = true }));
    }
}
