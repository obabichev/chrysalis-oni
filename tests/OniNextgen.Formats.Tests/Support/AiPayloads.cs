using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic AI data: the ONCC AI block (characters.md, "AI block"), CMBT and MELE profiles and the ONGS difficulty
/// factors (ai.md).
/// </summary>
public static class AiPayloads
{
    /// <summary>
    /// Writes <paramref name="ai"/> into an ONCC payload at the measured offsets (instance offsets − 8) and returns it;
    /// without <paramref name="into"/> a zeroed 0xCA0-byte class is made.
    /// </summary>
    public static byte[] OnccAi(OnccAi ai, byte[]? into = null)
    {
        var d = into ?? new byte[0xCA0 - 8];
        void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at - 8), v);
        void I32(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(at - 8), v);
        void I16(int at, int v) => BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(at - 8), (short)v);
        void F32(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at - 8), v);

        U32(0x128, (uint)ai.Flags);
        F32(0x12C, ai.RotationSpeed);
        I32(0x134, ai.DodgeReactFrames);
        F32(0x138, ai.DodgeTimeScale);
        F32(0x13C, ai.DodgeWeightScale);
        I32(0x294, ai.DeadMakeSureDelay);
        I32(0x298, ai.InvestigateBodyDelay);
        I32(0x29C, ai.LostContactDelay);
        I32(0x2A0, ai.DeadTauntChance);
        I32(0x2A4, ai.GoForGunChance);
        I32(0x2A8, ai.RunPickupChance);
        I16(0x2AC, ai.DefaultCombatId);
        I16(0x2AE, ai.DefaultMeleeId);
        for (int i = 0; i < Oncc.VocalisationCount; i++)
        {
            d[0x2B0 - 8 + i] = (byte)ai.Vocalisations.Chances[i];
            int at = 0x2BC - 8 + i * Oncc.VocalisationNameLength;
            Array.Clear(d, at, Oncc.VocalisationNameLength);
            Encoding.Latin1.GetBytes(ai.Vocalisations.Lines[i]).CopyTo(d, at);
        }
        var v = ai.Vision;
        F32(0x3FC, v.CentralDistance);
        F32(0x400, v.PeripheralDistance);
        F32(0x404, v.VerticalRange);
        F32(0x408, v.CentralRange);
        F32(0x40C, v.CentralMax);
        F32(0x410, v.PeripheralRange);
        F32(0x414, v.PeripheralMax);
        I32(0x418, ai.ContactDefiniteTicks);
        I32(0x41C, ai.ContactStrongTicks);
        I32(0x420, ai.ContactWeakTicks);
        I32(0x424, ai.AlertHighTicks);
        I32(0x428, ai.AlertMediumTicks);
        I32(0x42C, ai.AlertLowTicks);
        F32(0x430, ai.EarshotRadius);
        return d;
    }

    /// <summary>A CMBT object (0xB4 bytes from its type tag) at the measured offsets; panic stored melee, gunfire, sight, hurt.</summary>
    public static byte[] CombatObject(CombatProfile p, uint objectId = 0)
    {
        var d = new byte[CombatProfiles.Size];
        void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at), v);
        void F32(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at), v);
        U32(0x00, CombatProfiles.Id.Value);
        U32(0x04, objectId);
        Encoding.Latin1.GetBytes(p.Name).CopyTo(d, 0x24);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x64), (ushort)p.Id);
        for (int i = 0; i < 5; i++) U32(0x68 + 4 * i, (uint)p.Behaviors[i]);
        F32(0x7C, p.MediumRange);
        U32(0x80, (uint)p.MeleeOverride);
        U32(0x84, (uint)p.NoGun);
        F32(0x88, p.ShortRange);
        F32(0x8C, p.PursuitDistance);
        U32(0x90, (uint)p.Panic.Melee);
        U32(0x94, (uint)p.Panic.GunFire);
        U32(0x98, (uint)p.Panic.Sight);
        U32(0x9C, (uint)p.Panic.Hurt);
        F32(0xA0, p.Alarm.SearchDistance);
        F32(0xA4, p.Alarm.EnemyIgnoreDistance);
        F32(0xA8, p.Alarm.EnemyAttackDistance);
        U32(0xAC, (uint)p.Alarm.DamageThreshold);
        U32(0xB0, (uint)p.Alarm.FightTimer);
        return d;
    }

    /// <summary>Adds <c>BINACJBOCombat</c> holding the given profiles (data in <paramref name="raw"/>).</summary>
    public static int AddCombatBina(DatFileBuilder b, RawBlob raw, params CombatProfile[] profiles) =>
        PlacementPayloads.AddObjects(b, raw, CombatProfiles.BinaryName,
            profiles.Select((p, i) => CombatObject(p, (uint)(100 + i))).ToArray());

    /// <summary>
    /// A MELE object at the measured offsets (ai.md §4.2 "MELE layout"): the techniques of the three lists in order,
    /// their moves stored one after another in the same order.
    /// </summary>
    public static byte[] MeleeObject(MeleeProfile p, uint objectId = 0)
    {
        var techniques = p.Actions.Concat(p.Reactions).Concat(p.Spacing).ToList();
        int moveCount = techniques.Sum(t => t.Moves.Count);
        int movesAt = MeleeProfiles.HeaderSize + techniques.Count * MeleeProfiles.TechniqueSize;
        var d = new byte[movesAt + moveCount * MeleeProfiles.MoveSize];
        void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at), v);
        void I32(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(at), v);
        void F32(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at), v);
        U32(0x00, MeleeProfiles.Id.Value);
        U32(0x04, objectId);
        I32(0x24, p.Id);
        Encoding.Latin1.GetBytes(p.Name).CopyTo(d, 0x28);
        Encoding.Latin1.GetBytes(p.ClassName).CopyTo(d, 0x68);
        I32(0xA8, p.Notice);
        I32(0xAC, p.DodgeBase);
        I32(0xB0, p.DodgeExtra);
        I32(0xB4, p.DodgeDamageThreshold);
        I32(0xB8, p.BlockSingle);
        I32(0xBC, p.BlockGroup);
        var w = p.Weights;
        float[] weights = { w.NotBlocked, w.MustChangeStance, w.BlockedButUnblockable, w.BlockedButHasStagger, w.BlockedButHasBlockstun, w.Blocked, w.ThrowDanger };
        for (int i = 0; i < weights.Length; i++) F32(0xC0 + 4 * i, weights[i]);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0xDC), (ushort)p.DazedMin);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0xDE), (ushort)p.DazedMax);
        U32(0xE0, (uint)p.Actions.Count);
        U32(0xE4, (uint)p.Reactions.Count);
        U32(0xE8, (uint)p.Spacing.Count);
        U32(0xEC, (uint)moveCount);
        int move = 0;
        for (int i = 0; i < techniques.Count; i++)
        {
            var t = techniques[i];
            int at = MeleeProfiles.HeaderSize + i * MeleeProfiles.TechniqueSize;
            Encoding.Latin1.GetBytes(t.Name).CopyTo(d, at);
            U32(at + 0x40, (uint)t.Flags);
            I32(at + 0x44, t.Weight);
            I32(at + 0x48, t.Importance);
            I32(at + 0x4C, t.RepeatDelay);
            U32(at + 0x50, (uint)t.Moves.Count);
            U32(at + 0x54, (uint)move);
            foreach (var m in t.Moves)
            {
                int mat = movesAt + move++ * MeleeProfiles.MoveSize;
                U32(mat, (uint)m.Kind << 28 | (uint)m.Type);
                F32(mat + 4, m.P0);
                F32(mat + 8, m.P1);
                F32(mat + 12, m.P2);
            }
        }
        return d;
    }

    /// <summary>Adds <c>BINACJBOMelee Profile</c> holding the given profiles (data in <paramref name="raw"/>).</summary>
    public static int AddMeleeBina(DatFileBuilder b, RawBlob raw, params MeleeProfile[] profiles) =>
        PlacementPayloads.AddObjects(b, raw, MeleeProfiles.BinaryName,
            profiles.Select((p, i) => MeleeObject(p, (uint)(200 + i))).ToArray());

    /// <summary>An <c>ONGSgame_settings</c> payload (0xF60 bytes) holding only the difficulty factors.</summary>
    public static byte[] GameSettings(DifficultyFactors easy, DifficultyFactors normal, DifficultyFactors hard)
    {
        var w = new PayloadWriter().At(DifficultySettings.FactorsOffset);
        foreach (var column in new Func<DifficultyFactors, float>[]
                 {
                     f => f.MeleeNotice, f => f.BlockChance, f => f.DodgeChance, f => f.WeaponInaccuracy, f => f.EnemyHealth,
                     f => f.PlayerHealth,
                 })
            w.Single(column(easy)).Single(column(normal)).Single(column(hard));
        return w.At(0xF60).ToArray();
    }
}
