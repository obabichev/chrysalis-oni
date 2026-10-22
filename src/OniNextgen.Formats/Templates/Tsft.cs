using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Bitmap fonts (docs/formats/hud.md §3.1). <c>TSFF</c>: 0x18 link to the language's line-breaking rules (TSFL),
/// 0x1C uint32 count, 0x20 TSFT links. <c>TSFT</c>: 0x0E uint16 size, 0x10 uint32 style, 0x14 int16 ascent, 0x16 descent,
/// 0x18 leading height, 0x1A leading width, 0x1C 256 TSGA links (glyph pages: the high byte of a code), 0x41C uint32
/// count of 32-bit words of pixels, 0x420 the pixels. <c>TSGA</c>: 256 glyphs × 20 bytes from 0x08: uint16 code, uint16
/// advance, int16 width, height, origin x, origin y, uint32 offset (in 32-bit words) into the font's pixels, then 4
/// unused bytes. Pixels are one byte each, row-major, inverted (0x00 = ink, 0xFF = clear).
/// </summary>
public static class Tsft
{
    public static readonly Tag FamilyId = Tag.Parse("TSFF"), FontId = Tag.Parse("TSFT"), GlyphsId = Tag.Parse("TSGA");

    /// <summary>The family the UI uses.</summary>
    public const string DefaultFamily = "TSFFTahoma";

    public const int PagesAt = 0x1C, PageCount = 256, WordCountAt = 0x41C, PixelsAt = 0x420, GlyphsAt = 0x08, GlyphSize = 20;

    /// <summary>Reads a font family and every font it links (links that resolve nowhere are skipped).</summary>
    public static OniFontFamily ReadFamily(InstanceRef tsff, LevelFiles files)
    {
        var r = new InstanceReader(tsff, FamilyId);
        string name = tsff.Descriptor.Name is { Length: > 4 } n ? n[4..] : tsff.Descriptor.Name ?? "";
        var language = files.LinkedDescriptor(tsff, r.ReadInt32(0x18))?.Name;
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var fonts = new List<OniFont>(count);
        for (int i = 0; i < count; i++)
            if (files.Resolve(tsff, r.ReadInt32(0x20 + 4 * i)) is { } font)
                fonts.Add(ReadFont(font, files));
        return new OniFontFamily(name, language, fonts);
    }

    /// <summary>Reads one font: its metrics and the glyphs of every page it links.</summary>
    public static OniFont ReadFont(InstanceRef tsft, LevelFiles files)
    {
        var r = new InstanceReader(tsft, FontId);
        int size = r.ReadUInt16(0x0E);
        var style = (OniFontStyle)r.ReadUInt32(0x10);
        int ascent = (short)r.ReadUInt16(0x14), descent = (short)r.ReadUInt16(0x16);
        int leadingHeight = (short)r.ReadUInt16(0x18), leadingWidth = (short)r.ReadUInt16(0x1A);
        int words = r.ReadArrayCount(WordCountAt, PixelsAt, 4);
        var pixels = tsft.Data.Slice(PixelsAt, words * 4);
        var glyphs = new Dictionary<int, OniGlyph>();
        for (int page = 0; page < PageCount; page++)
        {
            if (files.Resolve(tsft, r.ReadInt32(PagesAt + 4 * page)) is not { } tsga) continue;
            var g = new InstanceReader(tsga, GlyphsId);
            for (int i = 0; i < 256; i++)
            {
                int at = GlyphsAt + i * GlyphSize;
                if (at + GlyphSize > g.Size) break;
                int code = g.ReadUInt16(at), advance = g.ReadUInt16(at + 2);
                int width = (short)g.ReadUInt16(at + 4), height = (short)g.ReadUInt16(at + 6);
                int originX = (short)g.ReadUInt16(at + 8), originY = (short)g.ReadUInt16(at + 10);
                long offset = g.ReadUInt32(at + 12) * 4L;
                if (code == 0 && advance == 0 && width == 0) continue;   // an empty slot
                if (width < 0 || height < 0 || offset + (long)width * height > pixels.Length)
                    throw g.Error(at, $"glyph {code:X2} ({width}×{height} at word {offset / 4}) runs past the font's pixels");
                var alpha = new byte[width * height];
                var source = pixels.Slice((int)offset, width * height);
                for (int p = 0; p < alpha.Length; p++) alpha[p] = (byte)(255 - source[p]);
                glyphs[code] = new OniGlyph(code, advance, width, height, originX, originY, alpha);
            }
        }
        return new OniFont(size, style, ascent, descent, leadingHeight, leadingWidth, glyphs);
    }
}
