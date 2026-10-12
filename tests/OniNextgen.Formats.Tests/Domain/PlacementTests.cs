using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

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
