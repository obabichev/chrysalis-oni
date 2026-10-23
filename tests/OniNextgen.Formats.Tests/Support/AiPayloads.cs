using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic AI data: the ONCC AI block (characters.md, "AI block"), CMBT profiles and the ONGS difficulty factors (ai.md).</summary>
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
