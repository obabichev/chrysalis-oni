using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>One help label of the HUD: its text bytes (the data's code page) and its point relative to its dial's help picture.</summary>
public sealed record HudHelpLabel(byte[] Text, int X, int Y)
{
    /// <summary>The text byte that wraps every label in both sets [D] (a formatting code of the original's text drawing).</summary>
    public const byte Wrapper = 0x81;

    /// <summary>The label decoded, without its <see cref="Wrapper"/> bytes.</summary>
    public string TextOf(Encoding encoding) => encoding.GetString(Text.Where(b => b != Wrapper).ToArray());
}

/// <summary>
/// The HUD help overlay (<c>IGHHhud_help_info</c>, docs/formats/hud.md §1.2): the left and right help pictures (TXMP
/// names), their offsets from the dials, and the labels: the first <see cref="LeftCount"/> belong to the left (weapon)
/// dial, left-aligned at x; the rest to the right (health) dial, right-aligned at x; both vertically centred on y.
/// </summary>
public sealed record HudHelp(string? LeftPicture, string? RightPicture, (int X, int Y) LeftOffset, (int X, int Y) RightOffset,
    int LeftCount, IReadOnlyList<HudHelpLabel> Labels)
{
    public static readonly HudHelp Empty = new(null, null, (0, 0), (0, 0), 0, Array.Empty<HudHelpLabel>());
}

/// <summary>
/// <c>IGHH</c>: 0x24 left TXMP link, 0x28 right, 0x2C int16 x, y of the left offset, 0x30 of the right, 0x34 uint32 left
/// count, 0x38 right count, 0x3C total count, labels of 68 bytes from 0x40 (char[64] text, int16 x, y).
/// </summary>
public static class Ighh
{
    public static readonly Tag Id = Tag.Parse("IGHH");

    public const string InstanceName = "IGHHhud_help_info";
    public const int LabelsAt = 0x40, LabelSize = 68, TextLength = 64;

    public static HudHelp Read(InstanceRef ighh, LevelFiles files)
    {
        var r = new InstanceReader(ighh, Id);
        int count = r.ReadArrayCount(0x3C, LabelsAt, LabelSize);
        var labels = new List<HudHelpLabel>(count);
        for (int i = 0; i < count; i++)
        {
            int at = LabelsAt + i * LabelSize;
            labels.Add(new HudHelpLabel(Wmdd.Bytes(ighh.Data, at, TextLength), (short)r.ReadUInt16(at + 64), (short)r.ReadUInt16(at + 66)));
        }
        return new HudHelp(files.LinkedDescriptor(ighh, r.ReadInt32(0x24))?.Name, files.LinkedDescriptor(ighh, r.ReadInt32(0x28))?.Name,
            ((short)r.ReadUInt16(0x2C), (short)r.ReadUInt16(0x2E)), ((short)r.ReadUInt16(0x30), (short)r.ReadUInt16(0x32)),
            Math.Min((int)r.ReadUInt32(0x34), count), labels);
    }
}
