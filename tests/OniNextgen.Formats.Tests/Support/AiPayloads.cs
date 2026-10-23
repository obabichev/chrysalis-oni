using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic AI data: the ONCC AI block (characters.md, "AI block").</summary>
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
}
