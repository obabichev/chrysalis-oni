using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>What an AI does in a range band (CMBT behaviours; OniSplit's names, stored values measured).</summary>
public enum CombatBehavior
{
    None, Stare, HoldAndFire, FiringCharge, Melee, BarabasShoot, BarabasAdvance, BarabasMelee, SuperNinjaFireball,
    SuperNinjaAdvance, SuperNinjaMelee, RunForAlarm, MutantMuroMelee, MuroThunderbolt,
}

/// <summary>The five range bands of a profile, in stored order (ai.md §4.1).</summary>
public enum CombatRange
{
    LongRange, MediumRange, ShortRange, MediumRetreat, LongRetreat,
}

/// <summary>When an armed AI switches to hand-to-hand combat (CMBT melee override, stored values).</summary>
public enum MeleeOverride
{
    None, IfPunched, IfAttackOpportunity, ShortRange, MediumRange, AlwaysMelee,
}

/// <summary>What an AI without a usable gun does (CMBT, stored values).</summary>
public enum NoGunBehavior
{
    Melee, Retreat, RunForAlarm,
}

/// <summary>
/// How long a non-combatant panics, in ticks, by what caused it (R-Panic). Stored melee, gunfire, sight, hurt [L]
/// (OniSplit labels the four slots Hurt, GunFire, Melee, Sight: its labels are wrong).
/// </summary>
public sealed record CombatPanic(int Hurt, int GunFire, int Melee, int Sight);

/// <summary>The alarm-run settings of a profile (R-Alarm; behaviour in 5b-4): distances in units, the fight timer in ticks.</summary>
public sealed record CombatAlarm(float SearchDistance, float EnemyIgnoreDistance, float EnemyAttackDistance,
    int DamageThreshold, int FightTimer);

/// <summary>
/// One CMBT combat profile (docs/formats/ai.md §1, "CMBT layout"): the behaviour of each range band in
/// <see cref="CombatRange"/> order, the band limits, when to melee, what to do without a gun, the pursuit distance (0 =
/// always pursue), the panic timers and the alarm settings.
/// </summary>
public sealed record CombatProfile(int Id, string Name, IReadOnlyList<CombatBehavior> Behaviors, float MediumRange,
    MeleeOverride MeleeOverride, NoGunBehavior NoGun, float ShortRange, float PursuitDistance, CombatPanic Panic,
    CombatAlarm Alarm)
{
    /// <summary>
    /// The engine's built-in settings for a combat id that names no profile [L]: hold and fire in every band, short 40,
    /// medium 200, melee at short range, melee without a gun, pursuit 200, panic hurt 1200 / gunfire 900 / melee 600 /
    /// sight 600, alarm 300 / 80 / 0 / 30 / 360.
    /// </summary>
    public static readonly CombatProfile BuiltIn = new(-1, "(built-in)", Enumerable.Repeat(CombatBehavior.HoldAndFire, 5).ToArray(),
        200, MeleeOverride.ShortRange, NoGunBehavior.Melee, 40, 200, new CombatPanic(1200, 900, 600, 600),
        new CombatAlarm(300, 80, 0, 30, 360));

    public CombatBehavior Behavior(CombatRange range) => Behaviors[(int)range];
}

/// <summary>
/// The CMBT objects of level0's <c>BINACJBOCombat</c> (OBJC list). Each object, from its type tag: 0x24 char[64] name,
/// 0x64 uint16 id, 0x66 uint16 flags (zero), 0x68 uint32[5] behaviours, 0x7C float medium range, 0x80 uint32 melee
/// override, 0x84 uint32 no-gun behaviour, 0x88 float short range, 0x8C float pursuit distance, 0x90 uint32[4] panic
/// melee, gunfire, sight, hurt, 0xA0 float alarm search, ignore-enemy and attack-enemy distances, 0xAC uint32 damage
/// threshold, 0xB0 uint32 fight timer (0xB4 bytes).
/// </summary>
public static class CombatProfiles
{
    public const string BinaryName = "BINACJBOCombat";
    public static readonly Tag Id = Tag.Parse("CMBT");
    public const int Size = 0xB4;

    /// <summary>The profiles by id; empty when level0 has no combat list. Bad data is a format error.</summary>
    public static IReadOnlyDictionary<int, CombatProfile> Read(InstanceFile level0)
    {
        var result = new Dictionary<int, CombatProfile>();
        if (!level0.TryFind(BinaryName, out int index)) return result;
        var bina = new InstanceRef(level0, index);
        string context = $"{level0.FileName} #{index} {bina.Tag}";
        foreach (var o in Objc.Parse(Bina.ReadData(bina), context).Objects.Where(o => o.Type == Id))
        {
            var p = ReadObject(o, context);
            if (!result.TryAdd(p.Id, p)) throw new OniFormatException(context, $"CMBT id {p.Id} appears twice");
        }
        return result;
    }

    public static CombatProfile ReadObject(ObjcObject o, string context)
    {
        if (o.Data.Length < Size)
            throw new OniFormatException(context, $"CMBT object {o.Id} has {o.Data.Length} bytes, expected {Size}");
        var d = o.Data;
        uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
        int I32(int at) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at));
        float F32(int at) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(at));
        string name = Encoding.Latin1.GetString(d, 0x24, 64).Split('\0')[0];
        var behaviors = new CombatBehavior[5];
        for (int i = 0; i < 5; i++) behaviors[i] = (CombatBehavior)U32(0x68 + 4 * i);
        return new CombatProfile(BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x64)), name, behaviors, F32(0x7C),
            (MeleeOverride)U32(0x80), (NoGunBehavior)U32(0x84), F32(0x88), F32(0x8C),
            new CombatPanic(Hurt: I32(0x9C), GunFire: I32(0x94), Melee: I32(0x90), Sight: I32(0x98)),
            new CombatAlarm(F32(0xA0), F32(0xA4), F32(0xA8), I32(0xAC), I32(0xB0)));
    }
}
