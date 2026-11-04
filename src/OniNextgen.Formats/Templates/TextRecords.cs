using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

// Text the scripts show (docs/formats/sound.md §5.1, §5.5, §5.6): the subtitle and message tables (SUBT), the text
// consoles (TxtC) and the objectives (OPge), whose pages are IGPA → IGPG → IGSA → IGSt. Text bytes are decoded by the
// caller's encoding (R-TextEncoding); keys and names are ASCII.

/// <summary>One SUBT entry: its key and its text bytes, undecoded.</summary>
public sealed record SubtitleEntry(string Key, byte[] Text);

/// <summary>
/// One IGSt paragraph: <see cref="Colour"/> is ARGB (0 = the default), <see cref="Size"/>, <see cref="Style"/> and
/// <see cref="Flags"/> as stored (headings: size 7, style 1, flags 14).
/// </summary>
public sealed record TextParagraph(string Text, uint Colour, int Size, int Style, int Flags)
{
    /// <summary>The font family instance name (0x08 link; null = none).</summary>
    public string? Family { get; init; }

    /// <summary>The paragraph's font fields, applied over the page's by <see cref="Flags"/> (hud.md §3.2).</summary>
    public FontInfo Font => new(Family, Style, Colour, Size, (FontInfoFields)Flags);
}

/// <summary>One page: its picture (instance name without the tag prefix; null = none), text and hint paragraphs.</summary>
public sealed record TextPage(string? Picture, IReadOnlyList<TextParagraph> Text, IReadOnlyList<TextParagraph> Hint)
{
    /// <summary>The page's font fields (IGPG 0x08 family, 0x0C style, 0x10 shade, 0x14 size, 0x16 flags); null = inherit all.</summary>
    public FontInfo? Font { get; init; }
}

/// <summary>A text console (TxtC), named without the TxtC prefix.</summary>
public sealed record TextConsole(string Name, IReadOnlyList<TextPage> Pages);

/// <summary>A level's objective pages (OPge).</summary>
public sealed record ObjectivePages(int Level, IReadOnlyList<TextPage> Pages);

public static class Subt
{
    public static readonly Tag Id = Tag.Parse("SUBT");

    /// <summary>
    /// Reads a SUBT table: 0x18 .raw offset of the text block, 0x1C count, 0x20 one offset per entry into that block;
    /// each entry is <c>key\0text\0</c>. Entries keep their file order.
    /// </summary>
    public static IReadOnlyList<SubtitleEntry> Read(InstanceRef instance, LevelFiles files)
    {
        var r = new InstanceReader(instance, Id);
        uint blockOffset = r.ReadUInt32(0x18);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var offsets = new int[count];
        for (int i = 0; i < count; i++)
        {
            offsets[i] = r.ReadInt32(0x20 + i * 4);
            if (offsets[i] < 0) throw r.Error(0x20 + i * 4, $"entry {i} has offset {offsets[i]}");
        }
        var raw = instance.File.Raw ?? throw r.Error(0x18, "the text block needs the .raw, which is missing");
        if (count == 0) return Array.Empty<SubtitleEntry>();

        // The block's length is not stored: read past the last entry until both of its strings have ended.
        long start = blockOffset;
        int length = Math.Min(offsets.Max() + 1024, (int)Math.Min(int.MaxValue, raw.Length - start));
        byte[] block;
        while (true)
        {
            block = raw.Read(start, length);
            if (EntryEnd(block, offsets.Max()) >= 0 || start + length >= raw.Length) break;
            length = (int)Math.Min(raw.Length - start, length * 2L);
        }
        var result = new SubtitleEntry[count];
        for (int i = 0; i < count; i++)
        {
            int keyEnd = Array.IndexOf(block, (byte)0, offsets[i]);
            int textEnd = keyEnd < 0 ? -1 : Array.IndexOf(block, (byte)0, keyEnd + 1);
            if (textEnd < 0) throw r.Error(0x20 + i * 4, $"entry {i} runs past the end of the .raw");
            result[i] = new SubtitleEntry(Encoding.Latin1.GetString(block, offsets[i], keyEnd - offsets[i]),
                block[(keyEnd + 1)..textEnd]);
        }
        return result;
    }

    private static int EntryEnd(byte[] block, int at)
    {
        if (at >= block.Length) return -1;
        int keyEnd = Array.IndexOf(block, (byte)0, at);
        return keyEnd < 0 ? -1 : Array.IndexOf(block, (byte)0, keyEnd + 1);
    }
}

public static class TextRecords
{
    public static readonly Tag TxtC = Tag.Parse("TxtC"), OPge = Tag.Parse("OPge"), IGPA = Tag.Parse("IGPA"),
        IGPG = Tag.Parse("IGPG"), IGSA = Tag.Parse("IGSA"), IGSt = Tag.Parse("IGSt");

    /// <summary>Bytes of IGSt paragraph text (char[384] at 0x18).</summary>
    public const int ParagraphLength = 384;

    /// <summary>A text console: 0x08 link to its IGPA. A page without a picture shows the nearest earlier page's.</summary>
    public static TextConsole ReadConsole(InstanceRef txtc, LevelFiles files, Encoding encoding)
    {
        var r = new InstanceReader(txtc, TxtC);
        string name = txtc.Descriptor.Name is { } n && n.StartsWith("TxtC", StringComparison.Ordinal) ? n[4..] : txtc.Descriptor.Name ?? "";
        return new TextConsole(name, Pages(txtc, files, r.ReadInt32(0x08), encoding));
    }

    /// <summary>Objective pages: 0x0A int16 level number, 0x0C link to the IGPA.</summary>
    public static ObjectivePages ReadObjectives(InstanceRef opge, LevelFiles files, Encoding encoding)
    {
        var r = new InstanceReader(opge, OPge);
        return new ObjectivePages((short)r.ReadUInt16(0x0A), Pages(opge, files, r.ReadInt32(0x0C), encoding));
    }

    /// <summary>One IGPG page on its own (the pause screen's item, weapon and diary pages, hud.md §3.4).</summary>
    public static TextPage ReadPage(InstanceRef igpg, LevelFiles files, Encoding encoding)
    {
        var r = new InstanceReader(igpg, IGPG);
        var pictureName = files.LinkedDescriptor(igpg, r.ReadInt32(0x18))?.Name;
        var font = new FontInfo(files.LinkedDescriptor(igpg, r.ReadInt32(0x08))?.Name, (int)r.ReadUInt32(0x0C), r.ReadUInt32(0x10),
            (short)r.ReadUInt16(0x14), (FontInfoFields)r.ReadUInt16(0x16));
        return new TextPage(pictureName is { Length: > 4 } ? pictureName[4..] : null, Paragraphs(igpg, files, r.ReadInt32(0x1C), encoding),
            Paragraphs(igpg, files, r.ReadInt32(0x20), encoding)) { Font = font };
    }

    private static IReadOnlyList<TextPage> Pages(InstanceRef from, LevelFiles files, int link, Encoding encoding)
    {
        if (files.Resolve(from, link) is not { } igpa) return Array.Empty<TextPage>();
        var pages = new List<TextPage>();
        string? picture = null;
        foreach (var igpg in Links(igpa, files, IGPA))
        {
            var r = new InstanceReader(igpg, IGPG);
            var pictureName = files.LinkedDescriptor(igpg, r.ReadInt32(0x18))?.Name;
            if (pictureName is { Length: > 4 }) picture = pictureName[4..];
            var font = new FontInfo(files.LinkedDescriptor(igpg, r.ReadInt32(0x08))?.Name, (int)r.ReadUInt32(0x0C), r.ReadUInt32(0x10),
                (short)r.ReadUInt16(0x14), (FontInfoFields)r.ReadUInt16(0x16));
            pages.Add(new TextPage(picture, Paragraphs(igpg, files, r.ReadInt32(0x1C), encoding),
                Paragraphs(igpg, files, r.ReadInt32(0x20), encoding)) { Font = font });
        }
        return pages;
    }

    private static IReadOnlyList<TextParagraph> Paragraphs(InstanceRef from, LevelFiles files, int link, Encoding encoding)
    {
        if (files.Resolve(from, link) is not { } igsa) return Array.Empty<TextParagraph>();
        return Links(igsa, files, IGSA).Select(igst =>
        {
            var r = new InstanceReader(igst, IGSt);
            var bytes = igst.Data.Slice(0x18, Math.Min(ParagraphLength, igst.Data.Length - 0x18));
            int end = bytes.IndexOf((byte)0);
            return new TextParagraph(encoding.GetString(end < 0 ? bytes : bytes[..end]), r.ReadUInt32(0x10),
                (short)r.ReadUInt16(0x14), (int)r.ReadUInt32(0x0C), r.ReadUInt16(0x16))
            {
                Family = files.LinkedDescriptor(igst, r.ReadInt32(0x08))?.Name,
            };
        }).ToList();
    }

    /// <summary>An array instance (IGPA, IGSA): 0x1C uint32 count, links from 0x20; unresolved links are skipped.</summary>
    private static List<InstanceRef> Links(InstanceRef array, LevelFiles files, Tag tag)
    {
        var r = new InstanceReader(array, tag);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var result = new List<InstanceRef>(count);
        for (int i = 0; i < count; i++)
            if (files.Resolve(array, r.ReadInt32(0x20 + i * 4)) is { } target)
                result.Add(target);
        return result;
    }
}
