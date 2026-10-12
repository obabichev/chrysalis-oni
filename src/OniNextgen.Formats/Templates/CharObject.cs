using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

// Names follow OniSplit's enums (CharacterFlags, CharacterTeam, ...), with two OniSplit typos fixed
// (its "TeamBatle" is TeamBattle here, "Glanc" is Glance).

[Flags]
public enum CharacterFlags : uint
{
    None = 0,
    IsPlayer = 0x1, RandomCostume = 0x2, NotInitiallyPresent = 0x4, NonCombatant = 0x8, CanSpawnMultiple = 0x10,
    Spawned = 0x20, Unkillable = 0x40, InfiniteAmmo = 0x80, Omniscient = 0x100, HasLSI = 0x200, Boss = 0x400,
    UpgradeDifficulty = 0x800, NoAutoDrop = 0x1000,
}

public enum CharacterTeam : uint
{
    Konoko, TCTF, Syndicate, Neutral, SecurityGuard, RogueKonoko, Switzerland, SyndicateAccessory,
}

public enum CharacterJob : uint
{
    None, Idle, Guard, Patrol, TeamBattle, Combat, Melee, Alarm, Neutral, Panic,
}

public enum CharacterAlert
{
    Lull, Low, Medium, High, Combat,
}

public enum CharacterPursuit
{
    None, Forget, GoTo, Wait, Look, Move, Hunt, Glance,
}

public enum CharacterLostBehavior
{
    ReturnToJob, KeepLooking, FindAlarm,
}

/// <summary>A CHAR object (docs/formats/characters.md, "CHAR object"). Names exclude the ONCC/ONWC prefixes.</summary>
public sealed record CharObject(
    uint Id, uint EditorFlags, Vector3 Position, Vector3 Rotation, CharacterFlags Flags, string ClassName, string Name,
    string Weapon, string[] Scripts, int AdditionalHealth, CharacterJob Job, short PatrolPath, short CombatId,
    short MeleeId, short NeutralId, ushort[] Inventory, CharacterTeam Team, uint AmmoPercentage, CharacterAlert[] Alert,
    uint AlarmGroups, CharacterPursuit[] Pursuit, CharacterLostBehavior LostContact);

public static class CharObjects
{
    public static readonly Tag Id = Tag.Parse("CHAR");

    /// <summary>Bytes from the type tag to the end of the last field.</summary>
    public const int Size = 0x220;

    public static CharObject Read(ObjcObject o, string context)
    {
        if (o.Type != Id) throw new OniFormatException(context, $"object {o.Id} is a {o.Type}, expected CHAR");
        if (o.Data.Length < Size)
            throw new OniFormatException(context, $"CHAR object {o.Id} has {o.Data.Length} bytes, expected {Size}");
        var d = o.Data;
        return new CharObject(
            Id: o.Id, EditorFlags: o.EditorFlags, Position: o.Position, Rotation: o.Rotation,
            Flags: (CharacterFlags)U32(d, 0x24),
            ClassName: Text(d, 0x28, 64), Name: Text(d, 0x68, 32), Weapon: Text(d, 0x88, 64),
            Scripts: Enumerable.Range(0, 8).Select(i => Text(d, 0xC8 + i * 32, 32)).ToArray(),
            AdditionalHealth: (int)U32(d, 0x1C8), Job: (CharacterJob)U32(d, 0x1CC),
            PatrolPath: I16(d, 0x1D0), CombatId: I16(d, 0x1D2), MeleeId: I16(d, 0x1D4), NeutralId: I16(d, 0x1D6),
            Inventory: Enumerable.Range(0, 10).Select(i => (ushort)I16(d, 0x1D8 + i * 2)).ToArray(),
            Team: (CharacterTeam)U32(d, 0x1F0), AmmoPercentage: U32(d, 0x1F4),
            Alert: Enumerable.Range(0, 4).Select(i => (CharacterAlert)(int)U32(d, 0x1F8 + i * 4)).ToArray(),
            AlarmGroups: U32(d, 0x208),
            Pursuit: Enumerable.Range(0, 4).Select(i => (CharacterPursuit)(int)U32(d, 0x20C + i * 4)).ToArray(),
            LostContact: (CharacterLostBehavior)(int)U32(d, 0x21C));
    }

    private static uint U32(byte[] d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
    private static short I16(byte[] d, int at) => BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at));

    private static string Text(byte[] d, int at, int length)
    {
        var bytes = d.AsSpan(at, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}
