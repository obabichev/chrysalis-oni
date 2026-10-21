using System.Numerics;
using System.Text;
using OniNextgen.Formats;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class NeutralTests
{
    /// <summary>A NEUT object: 0x100 bytes of parameters, then 40 bytes per line (flags, 2 pad, anim, other anim, speech).</summary>
    public static byte[] Neut(uint id, string name, int neutralId, NeutralFlags flags, string afterTalk,
        params NeutralLine[] lines)
    {
        var d = LevelObjectPayloads.Object(ScriptCharacterReaders.Neutral, id, Vector3.Zero, Vector3.Zero,
            ScriptCharacterReaders.NeutralHeaderSize + lines.Length * ScriptCharacterReaders.NeutralLineSize);
        Encoding.Latin1.GetBytes(name).CopyTo(d, 0x24);
        BitConverter.GetBytes((short)neutralId).CopyTo(d, 0x44);
        BitConverter.GetBytes((short)lines.Length).CopyTo(d, 0x46);
        BitConverter.GetBytes((uint)flags).CopyTo(d, 0x48);
        for (int i = 0; i < 4; i++) BitConverter.GetBytes(new[] { 100f, 40f, 200f, 70f }[i]).CopyTo(d, 0x4C + i * 4);
        Encoding.Latin1.GetBytes("trigger_snd").CopyTo(d, 0x5C);
        Encoding.Latin1.GetBytes("abort_snd").CopyTo(d, 0x7C);
        Encoding.Latin1.GetBytes("enemy_snd").CopyTo(d, 0x9C);
        Encoding.Latin1.GetBytes(afterTalk).CopyTo(d, 0xBC);
        Encoding.Latin1.GetBytes("w1_tap").CopyTo(d, 0xDC);
        d[0xFC] = 1;
        d[0xFD] = 2;
        d[0xFE] = 3;
        d[0xFF] = 4;
        for (int i = 0; i < lines.Length; i++)
        {
            int at = ScriptCharacterReaders.NeutralHeaderSize + i * ScriptCharacterReaders.NeutralLineSize;
            BitConverter.GetBytes(lines[i].Flags).CopyTo(d, at);
            BitConverter.GetBytes(lines[i].Animation).CopyTo(d, at + 4);
            BitConverter.GetBytes(lines[i].OtherAnimation).CopyTo(d, at + 6);
            Encoding.Latin1.GetBytes(lines[i].Speech).CopyTo(d, at + 8);
        }
        return d;
    }

    private static ObjcObject Obj(byte[] data) => Objc.Parse(PlacementPayloads.ObjectList(data), "t").Objects[0];

    [Fact]
    public void A_neutral_behaviour_reads_its_parameters_and_lines()
    {
        var n = ScriptCharacterReaders.ReadNeutral(Obj(Neut(8001, "Talk_Test", 18, NeutralFlags.Uninterruptible, "after_talk",
            new NeutralLine(0, 202, 0, "line_one"), new NeutralLine(3, 202, 203, "line_two"))), "t");

        Assert.Equal((8001u, "Talk_Test", 18, NeutralFlags.Uninterruptible), (n.ObjectId, n.Name, n.NeutralId, n.Flags));
        Assert.Equal((100f, 40f, 200f, 70f), (n.TriggerRange, n.TalkRange, n.FollowRange, n.EnemyRange));
        Assert.Equal(("trigger_snd", "abort_snd", "enemy_snd", "after_talk"), (n.TriggerSpeech, n.AbortSpeech, n.EnemySpeech, n.AfterTalk));
        Assert.Equal(("w1_tap", 1, 2, 3, 4), (n.RewardWeapon, n.RewardClips, n.RewardCells, n.RewardHypos, n.RewardOther));
        Assert.Equal(new[] { new NeutralLine(0, 202, 0, "line_one"), new NeutralLine(3, 202, 203, "line_two") }, n.Lines);
        Assert.False(n.Lines[0].PlayerSpeaks);
        Assert.True(n.Lines[1].PlayerSpeaks);
        Assert.True(n.Lines[1].GivesItems);
    }

    [Fact]
    public void A_neutral_whose_lines_do_not_fit_is_a_format_error()
    {
        var data = Neut(1, "n", 1, NeutralFlags.None, "", new NeutralLine(0, 202, 0, "a"));
        BitConverter.GetBytes((short)2).CopyTo(data, 0x46);

        Assert.Contains("2 lines do not fit", Assert.Throws<OniFormatException>(() => ScriptCharacterReaders.ReadNeutral(
            new ObjcObject(ScriptCharacterReaders.Neutral, 1, 0, Vector3.Zero, Vector3.Zero, data), "t")).Message);
    }
}
