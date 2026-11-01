using System.Buffers.Binary;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The MELE decoder on synthetic objects (ai.md §4.2 "MELE layout").</summary>
public class MeleeProfileTests
{
    private static MeleeMove M(MeleeMoveKind kind, string name, float p0 = 0, float p1 = 0, float p2 = 0) =>
        MeleeMoveNames.TryParse(kind, name, out int type) ? new MeleeMove(kind, type, p0, p1, p2) : throw new ArgumentException(name);

    private static readonly MeleeTechnique Combo = new("Punch_Cmbo", MeleeTechniqueFlags.Interruptible, 80, 10, 0, new[]
    {
        M(MeleeMoveKind.Position, "CloseForward", 0, 15, 5), M(MeleeMoveKind.Attack, "P"), M(MeleeMoveKind.Attack, "PP"),
        M(MeleeMoveKind.Attack, "PPP"), M(MeleeMoveKind.Maneuver, "Pause", 0.7f),
    });

    private static readonly MeleeTechnique Throw = new("Low_Kick/Throw", MeleeTechniqueFlags.None, 10, 10, 180, new[]
    {
        M(MeleeMoveKind.Position, "CloseForward", 0, 12, 5), M(MeleeMoveKind.Attack, "KD"), M(MeleeMoveKind.Throw, "P_Front"),
    });

    private static readonly MeleeTechnique Roll = new("Roll Forward", MeleeTechniqueFlags.None, 80, 10, 0,
        new[] { M(MeleeMoveKind.Evade, "RollForward") });

    private static readonly MeleeTechnique Circle = new("Circle Left", MeleeTechniqueFlags.GenerousDirection | MeleeTechniqueFlags.Fearless,
        40, 7, 300, new[] { M(MeleeMoveKind.Maneuver, "CircleLeft", 0.8f, 120, 0), M(MeleeMoveKind.Maneuver, "RandomStop", 85) });

    private static readonly MeleeProfile Thug = new(39, "THUG_Wh", "thug_wh_1", 100, 10, 25, 30, 25, 10,
        new MeleeWeights(2, 0.5f, 1.5f, 1.2f, 0.7f, 0.5f, 2), 60, 100, new[] { Combo, Throw }, new[] { Roll }, new[] { Circle });

    private static InstanceFile Level0(params MeleeProfile[] profiles)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        AiPayloads.AddMeleeBina(b, raw, profiles);
        return InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));
    }

    private static MeleeProfile ReadOne(byte[] o) => MeleeProfiles.ReadObject(Objc.Parse(PlacementPayloads.ObjectList(o), "t").Objects[0], "t");

    private static void AssertSame(MeleeTechnique expected, MeleeTechnique actual)
    {
        Assert.Equal((expected.Name, expected.Flags, expected.Weight, expected.Importance, expected.RepeatDelay),
            (actual.Name, actual.Flags, actual.Weight, actual.Importance, actual.RepeatDelay));
        Assert.Equal(expected.Moves, actual.Moves);
    }

    [Fact]
    public void A_synthetic_profile_round_trips_every_field()
    {
        var read = MeleeProfiles.Read(Level0(Thug, Thug with { Id = 2, Name = "STRIKER_Easy", ClassName = "striker_easy_1" }));

        Assert.Equal(new[] { 2, 39 }, read.Keys.Order());
        var p = read[39];
        Assert.Equal((39, "THUG_Wh", "thug_wh_1"), (p.Id, p.Name, p.ClassName));
        Assert.Equal((100, 10, 25, 30, 25, 10), (p.Notice, p.DodgeBase, p.DodgeExtra, p.DodgeDamageThreshold, p.BlockSingle, p.BlockGroup));
        Assert.Equal(Thug.Weights, p.Weights);
        Assert.Equal((60, 100), (p.DazedMin, p.DazedMax));
        AssertSame(Combo, p.Actions[0]);
        AssertSame(Throw, p.Actions[1]);
        AssertSame(Roll, p.Reactions[0]);
        AssertSame(Circle, p.Spacing[0]);
        Assert.True(p.Actions[0].Has(MeleeTechniqueFlags.Interruptible));
        Assert.True(p.Spacing[0].Has(MeleeTechniqueFlags.Fearless));
        Assert.Equal(("STRIKER_Easy", "striker_easy_1"), (read[2].Name, read[2].ClassName));
        Assert.Empty(MeleeProfiles.Read(InstanceFile.Parse("level0_Final.dat", new DatFileBuilder().Build())));
    }

    [Fact]
    public void Technique_lists_split_actions_reactions_and_spacing_by_their_counts()
    {
        var p = ReadOne(AiPayloads.MeleeObject(Thug with { Actions = new[] { Combo }, Reactions = new[] { Roll, Throw }, Spacing = new[] { Circle, Combo, Roll } }));

        Assert.Equal(new[] { "Punch_Cmbo" }, p.Actions.Select(t => t.Name));
        Assert.Equal(new[] { "Roll Forward", "Low_Kick/Throw" }, p.Reactions.Select(t => t.Name));
        Assert.Equal(new[] { "Circle Left", "Punch_Cmbo", "Roll Forward" }, p.Spacing.Select(t => t.Name));

        var none = ReadOne(AiPayloads.MeleeObject(Thug with { Actions = new[] { Combo }, Reactions = Array.Empty<MeleeTechnique>(), Spacing = Array.Empty<MeleeTechnique>() }));
        Assert.Equal((1, 0, 0), (none.Actions.Count, none.Reactions.Count, none.Spacing.Count));
    }

    [Fact]
    public void Move_parameters_are_read_per_kind()
    {
        var p = ReadOne(AiPayloads.MeleeObject(Thug));
        var close = p.Actions[0].Moves[0];
        var circle = p.Spacing[0].Moves[0];
        var pause = p.Actions[0].Moves[4];

        Assert.Equal((MeleeMoveKind.Position, "CloseForward", 0f, 15f, 5f), (close.Kind, close.Name, close.P0, close.P1, close.P2));
        Assert.Equal((MeleeMoveKind.Maneuver, "CircleLeft", 0.8f, 120f, 0f), (circle.Kind, circle.Name, circle.P0, circle.P1, circle.P2));
        Assert.Equal((MeleeMoveKind.Maneuver, "Pause", 0.7f), (pause.Kind, pause.Name, pause.P0));
        Assert.Equal((MeleeMoveKind.Maneuver, "RandomStop", 85f), (p.Spacing[0].Moves[1].Kind, p.Spacing[0].Moves[1].Name, p.Spacing[0].Moves[1].P0));
        Assert.Equal(new[] { "CloseForward", "KD", "P_Front" }, p.Actions[1].Moves.Select(m => m.Name));
        Assert.Equal(new[] { MeleeMoveKind.Position, MeleeMoveKind.Attack, MeleeMoveKind.Throw }, p.Actions[1].Moves.Select(m => m.Kind));

        // The stored code: kind in the top four bits, type below (Throw P_Front = 0x40000000, Position CloseForward = 0x1000000C).
        var o = AiPayloads.MeleeObject(Thug);
        int movesAt = MeleeProfiles.HeaderSize + 4 * MeleeProfiles.TechniqueSize;
        Assert.Equal(0x1000000Cu, BinaryPrimitives.ReadUInt32LittleEndian(o.AsSpan(movesAt)));
        Assert.Equal(0x40000000u, BinaryPrimitives.ReadUInt32LittleEndian(o.AsSpan(movesAt + 7 * MeleeProfiles.MoveSize)));
        Assert.Equal((0, 4, 12, 16), ((int)MeleeMoveKind.Attack, (int)MeleeMoveKind.Throw, M(MeleeMoveKind.Position, "CloseForward").Type,
            M(MeleeMoveKind.Evade, "RollForward").Type));
    }

    [Fact]
    public void A_short_object_or_a_move_index_beyond_the_moves_is_a_format_error()
    {
        var o = AiPayloads.MeleeObject(Thug);

        Assert.Contains("expected at least 240", Assert.Throws<OniFormatException>(() => ReadOne(o[..0xE0])).Message);
        Assert.Contains("need", Assert.Throws<OniFormatException>(() => ReadOne(o[..^4])).Message);

        var beyond = (byte[])o.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(beyond.AsSpan(MeleeProfiles.HeaderSize + 0x54), 9);   // Punch_Cmbo's 5 moves from 9 of 11
        Assert.Contains("uses moves 9–13 of 11", Assert.Throws<OniFormatException>(() => ReadOne(beyond)).Message);

        var kind = (byte[])o.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(kind.AsSpan(MeleeProfiles.HeaderSize + 4 * MeleeProfiles.TechniqueSize), 0x50000000);
        Assert.Contains("has kind 5", Assert.Throws<OniFormatException>(() => ReadOne(kind)).Message);
    }

    [Fact]
    public void Duplicate_ids_are_a_format_error()
    {
        Assert.Contains("MELE id 39 appears twice", Assert.Throws<OniFormatException>(() => MeleeProfiles.Read(Level0(Thug, Thug))).Message);
    }

    [Fact]
    public void Unknown_move_types_name_themselves_with_a_question_mark()
    {
        Assert.Equal("?9", new MeleeMove(MeleeMoveKind.Attack, 9, 0, 0, 0).Name);
        Assert.Equal("?6", MeleeMoveNames.Name(MeleeMoveKind.Maneuver, 6));
        Assert.Equal(("P", "GETUP_KF", "R_P", "Taunt", "RollForward", "P_Behind"), (MeleeMoveNames.Name(MeleeMoveKind.Attack, 0),
            MeleeMoveNames.Name(MeleeMoveKind.Attack, 61), MeleeMoveNames.Name(MeleeMoveKind.Attack, 63), MeleeMoveNames.Name(MeleeMoveKind.Maneuver, 7),
            MeleeMoveNames.Name(MeleeMoveKind.Evade, 16), MeleeMoveNames.Name(MeleeMoveKind.Throw, 2)));
        Assert.True(MeleeMoveNames.TryParse("KF", out var kind, out int type));
        Assert.Equal((MeleeMoveKind.Attack, 23), (kind, type));
        Assert.True(MeleeMoveNames.TryParse("RunJumpForward", out kind, out type));
        Assert.Equal((MeleeMoveKind.Position, 16), (kind, type));
        Assert.True(MeleeMoveNames.TryParse(MeleeMoveKind.Evade, "RunJumpForward", out type));
        Assert.Equal(8, type);
        Assert.False(MeleeMoveNames.TryParse("?9", out _, out _));
    }

    [Fact]
    public void Melee_ids_resolve_minus_one_silently_and_unknown_ids_with_a_warning()
    {
        var data = LevelWorlds.Data(meleeProfiles: new Dictionary<int, MeleeProfile> { [39] = Thug });
        var warnings = new List<string>();

        Assert.Same(Thug, data.MeleeProfile(39, warnings.Add));
        Assert.Null(data.MeleeProfile(-1, warnings.Add));
        Assert.Null(data.MeleeProfile(77, warnings.Add));
        Assert.Null(data.MeleeProfile(77, warnings.Add));

        Assert.Equal(new[] { "melee profile 77 does not exist; no melee profile", "melee profile 77 does not exist; no melee profile" }, warnings);
        Assert.Empty(LevelWorlds.Data().MeleeProfiles);
    }
}
