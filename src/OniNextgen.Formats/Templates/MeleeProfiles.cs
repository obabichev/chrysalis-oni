using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>The five kinds of MELE move, by the stored value in a move's top four bits (ai.md §4.2, "MELE layout").</summary>
public enum MeleeMoveKind
{
    Attack, Position, Maneuver, Evade, Throw,
}

/// <summary>A MELE technique's flags (stored values measured; Fearless is never set in the data).</summary>
[Flags]
public enum MeleeTechniqueFlags : uint
{
    None = 0, Interruptible = 1, GenerousDirection = 2, Fearless = 4,
}

/// <summary>
/// One move of a technique: its kind, its type within the kind (<see cref="MeleeMoveNames"/>) and three stored
/// parameters whose meaning depends on the move (ai.md §4.2): positions min run-in, max run-in, tolerance; advance
/// duration (seconds), min range, threshold; retreat duration, max range, threshold; circles duration, min angle, max
/// angle (degrees); pause, crouch, taunt and the get-ups their duration; random stop its chance (percent). Unused
/// slots are kept as stored (some hold leftovers).
/// </summary>
public sealed record MeleeMove(MeleeMoveKind Kind, int Type, float P0, float P1, float P2)
{
    public string Name => MeleeMoveNames.Name(Kind, Type);

    public override string ToString() => $"{Kind} {Name}";
}

/// <summary>A technique: a named sequence of moves with its base weight, importance, repeat delay (ticks) and flags.</summary>
public sealed record MeleeTechnique(string Name, MeleeTechniqueFlags Flags, int Weight, int Importance, int RepeatDelay,
    IReadOnlyList<MeleeMove> Moves)
{
    public bool Has(MeleeTechniqueFlags flag) => (Flags & flag) != 0;

    public override string ToString() => Name;
}

/// <summary>The weight multipliers of a profile by the target's guard (ai.md §4.2), plus ThrowDanger (read, not applied).</summary>
public sealed record MeleeWeights(float NotBlocked, float MustChangeStance, float BlockedButUnblockable,
    float BlockedButHasStagger, float BlockedButHasBlockstun, float Blocked, float ThrowDanger);

/// <summary>
/// One MELE melee profile (docs/formats/ai.md §4.2): the class it was made for, the notice / dodge / block chances
/// (percent; the dodge extra scales up to the damage threshold), the guard multipliers, the dazed time (ticks) and the
/// three technique lists: actions (OniSplit's Attacks), reactions (Evades) and spacing (Maneuvers).
/// </summary>
public sealed record MeleeProfile(int Id, string Name, string ClassName, int Notice, int DodgeBase, int DodgeExtra,
    int DodgeDamageThreshold, int BlockSingle, int BlockGroup, MeleeWeights Weights, int DazedMin, int DazedMax,
    IReadOnlyList<MeleeTechnique> Actions, IReadOnlyList<MeleeTechnique> Reactions, IReadOnlyList<MeleeTechnique> Spacing)
{
    public override string ToString() => $"MELE {Id} {Name}";
}

/// <summary>
/// The MELE objects of level0's <c>BINACJBOMelee Profile</c> (OBJC list; ai.md §4.2 "MELE layout"). Each object, from
/// its type tag: 0x24 int32 id, 0x28 char[64] name, 0x68 char[64] class name, 0xA8 int32 notice, dodge base, dodge
/// extra, dodge damage threshold, block single, block group, 0xC0 float[7] guard multipliers, 0xDC uint16 dazed min
/// and max, 0xE0 uint32 action, reaction and spacing counts and the move count, 0xF0 the techniques (0x58 bytes each:
/// char[64] name, uint32 flags, weight, importance, repeat delay, move count, first move), then the moves (0x10 bytes
/// each: uint32 kind &lt;&lt; 28 | type, float[3] parameters).
/// </summary>
public static class MeleeProfiles
{
    public const string BinaryName = "BINACJBOMelee Profile";
    public static readonly Tag Id = Tag.Parse("MELE");
    public const int HeaderSize = 0xF0, TechniqueSize = 0x58, MoveSize = 0x10;

    /// <summary>The profiles by id; empty when level0 has no melee list. Bad data is a format error.</summary>
    public static IReadOnlyDictionary<int, MeleeProfile> Read(InstanceFile level0)
    {
        var result = new Dictionary<int, MeleeProfile>();
        if (!level0.TryFind(BinaryName, out int index)) return result;
        var bina = new InstanceRef(level0, index);
        string context = $"{level0.FileName} #{index} {bina.Tag}";
        foreach (var o in Objc.Parse(Bina.ReadData(bina), context).Objects.Where(o => o.Type == Id))
        {
            var p = ReadObject(o, context);
            if (!result.TryAdd(p.Id, p)) throw new OniFormatException(context, $"MELE id {p.Id} appears twice");
        }
        return result;
    }

    public static MeleeProfile ReadObject(ObjcObject o, string context)
    {
        var d = o.Data;
        if (d.Length < HeaderSize)
            throw new OniFormatException(context, $"MELE object {o.Id} has {d.Length} bytes, expected at least {HeaderSize}");
        int I32(int at) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at));
        uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
        float F32(int at) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(at));
        string Text(int at) => Encoding.Latin1.GetString(d, at, 64).Split('\0')[0];

        long actions = U32(0xE0), reactions = U32(0xE4), spacing = U32(0xE8), moveCount = U32(0xEC);
        long techniques = actions + reactions + spacing;
        long movesAt = HeaderSize + techniques * TechniqueSize, size = movesAt + moveCount * MoveSize;
        if (size > d.Length)
            throw new OniFormatException(context, $"MELE object {o.Id} has {d.Length} bytes, its {techniques} techniques and {moveCount} moves need {size}");

        var moves = new MeleeMove[moveCount];
        for (int i = 0; i < moveCount; i++)
        {
            int at = (int)movesAt + i * MoveSize;
            uint code = U32(at);
            if (code >> 28 > (uint)MeleeMoveKind.Throw)
                throw new OniFormatException(context, $"MELE object {o.Id} move {i} has kind {code >> 28}");
            moves[i] = new MeleeMove((MeleeMoveKind)(code >> 28), (int)(code & 0x0FFFFFFF), F32(at + 4), F32(at + 8), F32(at + 12));
        }

        var all = new MeleeTechnique[techniques];
        for (int i = 0; i < techniques; i++)
        {
            int at = HeaderSize + i * TechniqueSize;
            string name = Text(at);
            uint count = U32(at + 0x50), first = U32(at + 0x54);
            if (first + (long)count > moveCount)
                throw new OniFormatException(context, $"MELE object {o.Id} technique '{name}' uses moves {first}–{first + count - 1} of {moveCount}");
            all[i] = new MeleeTechnique(name, (MeleeTechniqueFlags)U32(at + 0x40), I32(at + 0x44), I32(at + 0x48), I32(at + 0x4C),
                moves[(int)first..(int)(first + count)]);
        }

        return new MeleeProfile(I32(0x24), Text(0x28), Text(0x68), I32(0xA8), I32(0xAC), I32(0xB0), I32(0xB4), I32(0xB8), I32(0xBC),
            new MeleeWeights(F32(0xC0), F32(0xC4), F32(0xC8), F32(0xCC), F32(0xD0), F32(0xD4), F32(0xD8)),
            BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0xDC)), BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0xDE)),
            all[..(int)actions], all[(int)actions..(int)(actions + reactions)], all[(int)(actions + reactions)..]);
    }
}

/// <summary>
/// The names of the MELE move types, as the OniSplit export spells them (the community tool; ai.md §4.2). Only the
/// types the data uses are named; any other type names itself <c>?&lt;n&gt;</c>.
/// </summary>
public static class MeleeMoveNames
{
    private static readonly Dictionary<int, string> Attacks = new()
    {
        [0] = "P", [1] = "PP", [2] = "PPP", [3] = "PPPP", [4] = "PF", [5] = "PL", [6] = "PR", [7] = "PB", [8] = "PD",
        [19] = "K", [20] = "KK", [21] = "KKK", [22] = "KKKF", [23] = "KF", [24] = "KL", [25] = "KR", [26] = "KB", [27] = "KD",
        [38] = "PPK", [46] = "PPKK", [47] = "PPKKK", [48] = "PPKKKKK", [53] = "CS_P", [54] = "CS_K", [56] = "C_P2",
        [57] = "C_PF", [58] = "C_K1", [59] = "C_K2", [60] = "C_KF", [61] = "GETUP_KF", [62] = "GETUP_KB", [63] = "R_P",
        [64] = "R_K", [65] = "RB_P", [66] = "RB_K", [67] = "RL_P", [68] = "RL_K", [69] = "RR_P", [70] = "RR_K",
        [71] = "R_SLIDE", [72] = "J_P", [73] = "J_K", [74] = "JF_P", [76] = "JF_K", [79] = "JB_K", [81] = "JL_K", [83] = "JR_K",
    };

    private static readonly Dictionary<int, string> Positions = new()
    {
        [0] = "RunForward", [1] = "RunLeft", [2] = "RunRight", [3] = "RunBack", [4] = "JumpUp", [5] = "JumpForward",
        [9] = "StartToCrouch", [10] = "Crouch", [11] = "Stand", [12] = "CloseForward", [13] = "CloseLeft",
        [14] = "CloseRight", [15] = "CloseBack", [16] = "RunJumpForward", [17] = "RunJumpLeft", [18] = "RunJumpRight",
        [19] = "RunJumpBack",
    };

    private static readonly Dictionary<int, string> Maneuvers = new()
    {
        [0] = "Advance", [1] = "Retreat", [2] = "CircleLeft", [3] = "CircleRight", [4] = "Pause", [5] = "Crouch",
        [7] = "Taunt", [8] = "RandomStop", [9] = "GetUpForward", [10] = "GetUpBackward", [11] = "GetUpRollLeft",
        [12] = "GetUpRollRight", [13] = "BarabasWave",
    };

    private static readonly Dictionary<int, string> Evades = new()
    {
        [0] = "JumpForward", [2] = "JumpBack", [4] = "JumpLeft", [6] = "JumpRight", [8] = "RunJumpForward",
        [16] = "RollForward", [17] = "RollBackward", [18] = "RollLeft", [19] = "RollRight", [20] = "SlideForward",
        [21] = "SlideBack", [22] = "SlideLeft", [23] = "SlideRight",
    };

    private static readonly Dictionary<int, string> ThrowNames = new()
    {
        [0] = "P_Front", [1] = "K_Front", [2] = "P_Behind", [3] = "K_Behind", [4] = "RP_Front", [5] = "RK_Front",
        [6] = "RP_Behind", [7] = "RK_Behind", [8] = "P_FrontDisarm", [10] = "P_BehindDisarm", [16] = "P_FrontRifDisarm",
    };

    private static Dictionary<int, string> Table(MeleeMoveKind kind) => kind switch
    {
        MeleeMoveKind.Attack => Attacks,
        MeleeMoveKind.Position => Positions,
        MeleeMoveKind.Maneuver => Maneuvers,
        MeleeMoveKind.Evade => Evades,
        _ => ThrowNames,
    };

    public static string Name(MeleeMoveKind kind, int type) => Table(kind).TryGetValue(type, out var name) ? name : $"?{type}";

    /// <summary>The type of a named move of <paramref name="kind"/>; false for names the table does not know.</summary>
    public static bool TryParse(MeleeMoveKind kind, string name, out int type)
    {
        foreach (var (t, n) in Table(kind))
            if (n == name)
            {
                type = t;
                return true;
            }
        type = -1;
        return false;
    }

    /// <summary>
    /// The kind and type of a move name. Names shared by two kinds (JumpForward, RunJumpForward: Position and Evade;
    /// Crouch: Position and Maneuver) resolve to the first kind in <see cref="MeleeMoveKind"/> order; ask with a kind
    /// to get the other.
    /// </summary>
    public static bool TryParse(string name, out MeleeMoveKind kind, out int type)
    {
        foreach (var k in Enum.GetValues<MeleeMoveKind>())
            if (TryParse(k, name, out type))
            {
                kind = k;
                return true;
            }
        kind = MeleeMoveKind.Attack;
        type = -1;
        return false;
    }
}
