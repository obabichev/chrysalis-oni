namespace OniNextgen.Formats.Domain;

/// <summary>The style of a TSFT font (docs/formats/hud.md §3.1).</summary>
public enum OniFontStyle { Plain = 0, Bold = 1, Italic = 2 }

/// <summary>
/// One glyph of a bitmap font: its character code (a byte of the data's code page on page 0), the pen advance, the
/// bitmap's size, its origin (the pen position inside the bitmap: x from the left, y = the baseline from the top) and
/// its coverage, row-major, one byte per pixel (255 = ink, 0 = clear; the file stores it inverted).
/// </summary>
public sealed record OniGlyph(int Code, int Advance, int Width, int Height, int OriginX, int OriginY, byte[] Alpha);

/// <summary>One size and style of a font family (a TSFT): metrics in pixels and the glyphs by code.</summary>
public sealed record OniFont(int Size, OniFontStyle Style, int Ascent, int Descent, int LeadingHeight, int LeadingWidth,
    IReadOnlyDictionary<int, OniGlyph> Glyphs)
{
    /// <summary>The distance between baselines: ascent + descent + leading.</summary>
    public int LineHeight => Ascent + Descent + LeadingHeight;
}

/// <summary>A font family (TSFF): its name without the tag (e.g. <c>Tahoma</c>) and every size and style it has.</summary>
public sealed record OniFontFamily(string Name, string? Language, IReadOnlyList<OniFont> Fonts)
{
    public static readonly OniFontFamily Empty = new("", null, Array.Empty<OniFont>());

    /// <summary>The font of exactly <paramref name="size"/> and <paramref name="style"/>, null when the family has none.</summary>
    public OniFont? Find(int size, OniFontStyle style) => Fonts.FirstOrDefault(f => f.Size == size && f.Style == style);

    /// <summary>
    /// The font of <paramref name="style"/> (plain when the style is missing) whose size is nearest to
    /// <paramref name="size"/> (the smaller on a tie), null when the family is empty.
    /// </summary>
    public OniFont? Nearest(int size, OniFontStyle style)
    {
        var candidates = Fonts.Where(f => f.Style == style).ToList();
        if (candidates.Count == 0) candidates = Fonts.Where(f => f.Style == OniFontStyle.Plain).ToList();
        if (candidates.Count == 0) candidates = Fonts.ToList();
        return candidates.OrderBy(f => Math.Abs(f.Size - size)).ThenBy(f => f.Size).FirstOrDefault();
    }
}
