using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Which fields of a <see cref="FontInfo"/> override the inherited font (IGPG/IGSt flags).</summary>
[Flags]
public enum FontInfoFields { None = 0, Family = 1, Style = 2, Shade = 4, Size = 8 }

/// <summary>
/// A font description (docs/formats/hud.md §3.2): the family (instance name, e.g. <c>TSFFTahoma</c>; null = none), the
/// style (0 plain, 1 bold, 2 italic), the shade (ARGB) and the size; <see cref="Fields"/> says which of them a page or
/// paragraph sets (a dialog item's font sets all of them).
/// </summary>
public sealed record FontInfo(string? Family, int Style, uint Shade, int Size, FontInfoFields Fields)
{
    /// <summary><paramref name="over"/>'s fields where its flags name them, this font's elsewhere.</summary>
    public FontInfo Apply(FontInfo? over) => over is null ? this : new FontInfo(
        (over.Fields & FontInfoFields.Family) != 0 ? over.Family : Family,
        (over.Fields & FontInfoFields.Style) != 0 ? over.Style : Style,
        (over.Fields & FontInfoFields.Shade) != 0 ? over.Shade : Shade,
        (over.Fields & FontInfoFields.Size) != 0 ? over.Size : Size,
        Fields | over.Fields);
}

/// <summary>A rectangle of a dialog in its 640 × 480 coordinates.</summary>
public readonly record struct DialogRect(int X, int Y, int Width, int Height);

/// <summary>What a dialog item is (the window types the HUD dialogs use).</summary>
public enum DialogItemType { Box = 3, Button = 4, Text = 20 }

/// <summary>One item of a dialog: its title bytes (undecoded: the data's code page), type, id, flags, style, rectangle and font.</summary>
public sealed record DialogItem(byte[] Title, int Type, int Id, uint Flags, uint Style, DialogRect Rect, FontInfo Font)
{
    public string TitleText(Encoding encoding) => encoding.GetString(Title);
}

/// <summary>A dialog (WMDD): its name without the tag, title bytes, id, flags, style, rectangle and items in file order.</summary>
public sealed record DialogLayout(string Name, byte[] Title, int Id, uint Flags, uint Style, DialogRect Rect, IReadOnlyList<DialogItem> Items)
{
    public DialogItem? Item(int id) => Items.FirstOrDefault(i => i.Id == id);

    /// <summary>The item whose title bytes decode (Latin-1) to <paramref name="title"/> (the ASCII names such as <c>main_area</c>).</summary>
    public DialogItem? Named(string title) => Items.FirstOrDefault(i => Encoding.Latin1.GetString(i.Title) == title);
}

/// <summary>
/// Dialog descriptions (docs/formats/hud.md §3.2). <c>WMDD</c>: 0x08 char[256] title, 0x108 uint16 id, 0x10C uint32
/// flags, 0x110 uint32 style, 0x114 int16 x, y, width, height, 0x11C uint32 item count, items of 0x124 bytes from 0x120:
/// char[256] title, 0x100 uint16 window type, 0x102 uint16 id, 0x104 uint32 flags, 0x108 uint32 style, 0x10C int16 x,
/// y, width, height, 0x114 the font (family link, uint32 style, uint32 ARGB shade, 2 unused bytes, uint16 size).
/// </summary>
public static class Wmdd
{
    public static readonly Tag Id = Tag.Parse("WMDD");

    public const int ItemsAt = 0x120, ItemSize = 0x124, TitleLength = 256;

    public const string TextConsole = "WMDDdialog_text_console", PauseScreen = "WMDDpause_screen";

    public static DialogLayout Read(InstanceRef wmdd, LevelFiles files)
    {
        var r = new InstanceReader(wmdd, Id);
        string name = wmdd.Descriptor.Name is { Length: > 4 } n ? n[4..] : wmdd.Descriptor.Name ?? "";
        var title = Bytes(wmdd.Data, 0x08, TitleLength);
        int count = r.ReadArrayCount(0x11C, ItemsAt, ItemSize);
        var items = new List<DialogItem>(count);
        for (int i = 0; i < count; i++)
        {
            int at = ItemsAt + i * ItemSize;
            var family = files.LinkedDescriptor(wmdd, r.ReadInt32(at + 0x114))?.Name;
            var font = new FontInfo(family, (int)r.ReadUInt32(at + 0x118), r.ReadUInt32(at + 0x11C), r.ReadUInt16(at + 0x122),
                FontInfoFields.Family | FontInfoFields.Style | FontInfoFields.Shade | FontInfoFields.Size);
            items.Add(new DialogItem(Bytes(wmdd.Data, at, TitleLength), r.ReadUInt16(at + 0x100), r.ReadUInt16(at + 0x102),
                r.ReadUInt32(at + 0x104), r.ReadUInt32(at + 0x108), Rect(r, at + 0x10C), font));
        }
        return new DialogLayout(name, title, r.ReadUInt16(0x108), r.ReadUInt32(0x10C), r.ReadUInt32(0x110), Rect(r, 0x114), items);
    }

    private static DialogRect Rect(InstanceReader r, int at) =>
        new((short)r.ReadUInt16(at), (short)r.ReadUInt16(at + 2), (short)r.ReadUInt16(at + 4), (short)r.ReadUInt16(at + 6));

    /// <summary>A zero-terminated byte string of at most <paramref name="length"/> bytes.</summary>
    internal static byte[] Bytes(ReadOnlySpan<byte> data, int at, int length)
    {
        var bytes = data.Slice(at, Math.Min(length, data.Length - at));
        int end = bytes.IndexOf((byte)0);
        return (end < 0 ? bytes : bytes[..end]).ToArray();
    }
}
