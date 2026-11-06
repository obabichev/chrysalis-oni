using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

/// <summary>A font and the size to draw it at (pixels; for a bitmap font the original size × an integer factor).</summary>
public readonly record struct UiFont(Font Font, int Size)
{
    public float Ascent => Font.GetAscent(Size);
    public float Height => Font.GetHeight(Size);
    public float Width(string text) => Font.GetStringSize(text, HorizontalAlignment.Left, -1, Size).X;
}

/// <summary>
/// The UI fonts (R-OniFont; the ruling "Fonts and notes"): the original's Tahoma design. The system Tahoma (vector,
/// sharp; macOS and Windows ship it) is used where it is installed; otherwise, or with the <c>classic_bitmap_font</c>
/// setting, the user's own bitmap Tahoma decoded from level0 (<c>TSFFTahoma</c>), integer-scaled with nearest
/// sampling (each glyph is enlarged into the atlas, so it is drawn 1:1). Both fall back to common Cyrillic-capable
/// families and Godot's default font for characters they lack, so the user's Windows-1251 (Russian) text always shows
/// without a font file in the repository. <see cref="Missing"/> is the level-load glyph check. Sizes are the original's
/// point sizes (7 is the default UI size, 10 the buttons, 12 the messages) at a scale of screen pixels per original
/// pixel (the original drew at 640 × 480).
/// </summary>
public static class UiFonts
{
    /// <summary>The families asked for, in order of preference: Tahoma, then Cyrillic-capable fallbacks.</summary>
    public static readonly string[] Families = { "Tahoma", "Helvetica Neue", "Arial", "Segoe UI", "DejaVu Sans", "Noto Sans" };

    /// <summary>Pixels per point at the original's 96 dpi (a size-7 font has a 9.33-pixel em).</summary>
    public const float PixelsPerPoint = 96f / 72f;

    private static Font? _default, _bold;
    private static bool? _systemTahoma;
    private static OniFontFamily? _family;
    private static Encoding? _encoding;
    private static readonly Dictionary<(int Size, OniFontStyle Style, int Factor), FontFile> Bitmaps = new();
    private static readonly Dictionary<(int Size, bool Bold, float Scale), UiFont> Chosen = new();
    private static bool? _usesBitmap;

    /// <summary>The UI font (system families).</summary>
    public static Font Default => _default ??= Make(400);

    /// <summary>The bold UI font (system families).</summary>
    public static Font Bold => _bold ??= Make(700);

    /// <summary>The <c>classic_bitmap_font</c> setting: always the decoded bitmap font (when the data has one).</summary>
    public static bool Classic
    {
        get => _classic;
        set
        {
            _classic = value;
            _usesBitmap = null;
            Chosen.Clear();
        }
    }

    private static bool _classic;

    /// <summary>Tahoma is installed (macOS, Windows).</summary>
    public static bool SystemTahoma => _systemTahoma ??= FontChoice.IsTahoma(OS.GetSystemFontPath("Tahoma"));

    /// <summary>The bitmap font is drawn: chosen, or no system Tahoma; and the data had one.</summary>
    public static bool UsesBitmap => _usesBitmap ??= FontChoice.UsesBitmap(Classic, SystemTahoma, _family?.Fonts.Count ?? 0);

    /// <summary>What the UI shows as its font, for the log.</summary>
    public static string Describe() => UsesBitmap ? $"bitmap {_family!.Name} from the data" : SystemTahoma ? "system Tahoma" : "system fallback families";

    /// <summary>The decoded font family and the code page its glyph codes are in (the level text's encoding).</summary>
    public static void SetBitmapFamily(OniFontFamily family, Encoding encoding)
    {
        if (ReferenceEquals(family, _family) && Equals(encoding, _encoding)) return;
        _family = family;
        _encoding = encoding;
        _usesBitmap = null;
        Chosen.Clear();
        foreach (var font in Bitmaps.Values) font.Dispose();
        Bitmaps.Clear();
    }

    /// <summary>The font for original point size <paramref name="size"/> at <paramref name="scale"/> screen pixels per original pixel.</summary>
    public static UiFont At(int size, bool bold, float scale)
    {
        // Cached per size, weight and scale: the HUD asks for the same few every frame.
        if (Chosen.TryGetValue((size, bold, scale), out var chosen)) return chosen;
        if (Chosen.Count > 256) Chosen.Clear();
        return Chosen[(size, bold, scale)] = Choose(size, bold, scale);
    }

    private static UiFont Choose(int size, bool bold, float scale)
    {
        if (UsesBitmap && _family!.Nearest(size, bold ? OniFontStyle.Bold : OniFontStyle.Plain) is { } font)
        {
            int factor = Mathf.Max(1, Mathf.RoundToInt(scale * size / font.Size));
            return new UiFont(Bitmap(font, factor), font.Size * factor);
        }
        return new UiFont(bold ? Bold : Default, Mathf.Max(6, Mathf.RoundToInt(size * PixelsPerPoint * scale)));
    }

    /// <summary>The distinct characters of <paramref name="texts"/> (whitespace and control characters aside) that no font of <see cref="Default"/> has.</summary>
    public static IReadOnlyList<char> Missing(IEnumerable<string> texts)
    {
        var font = Default;
        return texts.SelectMany(t => t).Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).Distinct()
            .Where(c => !font.HasChar(c)).OrderBy(c => c).ToList();
    }

    private static Font Make(int weight) => new SystemFont
    {
        FontNames = Families, FontWeight = weight, Antialiasing = TextServer.FontAntialiasing.Gray,
        Fallbacks = new Godot.Collections.Array<Font> { ThemeDB.FallbackFont },
    };

    /// <summary>
    /// A Godot bitmap font of <paramref name="font"/>'s glyphs enlarged <paramref name="factor"/> times (nearest), drawn at
    /// its fixed size: glyph indices are the characters (the data's code page decoded), the offset puts the bitmap's origin
    /// on the pen position.
    /// </summary>
    private static FontFile Bitmap(OniFont font, int factor)
    {
        var key = (font.Size, font.Style, factor);
        if (Bitmaps.TryGetValue(key, out var made)) return made;
        int px = font.Size * factor;
        var cache = new Vector2I(px, 0);
        var file = new FontFile
        {
            FixedSize = px, FixedSizeScaleMode = TextServer.FixedSizeScaleMode.IntegerOnly, GenerateMipmaps = false,
            SubpixelPositioning = TextServer.SubpixelPositioning.Disabled, Antialiasing = TextServer.FontAntialiasing.None,
            Fallbacks = new Godot.Collections.Array<Font> { font.Style == OniFontStyle.Bold ? Bold : Default },
        };
        file.SetCacheAscent(0, px, font.Ascent * factor);
        file.SetCacheDescent(0, px, (font.Descent + font.LeadingHeight) * factor);

        // Shelf-pack the enlarged glyphs into one atlas (white, coverage in alpha), one pixel apart.
        var glyphs = font.Glyphs.Values.OrderBy(g => g.Code).ToList();
        const int atlasWidth = 512;
        int x = 1, y = 1, row = 0;
        var places = new List<(OniGlyph Glyph, int X, int Y)>();
        foreach (var g in glyphs)
        {
            int w = g.Width * factor, h = g.Height * factor;
            if (x + w + 1 > atlasWidth)
            {
                x = 1;
                y += row + 1;
                row = 0;
            }
            places.Add((g, x, y));
            x += w + 1;
            row = Mathf.Max(row, h);
        }
        int atlasHeight = Mathf.Max(1, Mathf.NearestPo2(y + row + 1));
        var pixels = new byte[atlasWidth * atlasHeight * 2];
        foreach (var (g, gx, gy) in places)
            for (int py = 0; py < g.Height * factor; py++)
            for (int px2 = 0; px2 < g.Width * factor; px2++)
            {
                int at = ((gy + py) * atlasWidth + gx + px2) * 2;
                pixels[at] = 255;
                pixels[at + 1] = g.Alpha[py / factor * g.Width + px2 / factor];
            }
        using (var atlas = Image.CreateFromData(atlasWidth, atlasHeight, false, Image.Format.La8, pixels)) file.SetTextureImage(0, cache, 0, atlas);
        var encoding = _encoding ?? Encoding.Latin1;
        var mapped = new HashSet<int>();
        foreach (var (g, gx, gy) in places)
        {
            string text = g.Code < 256 ? encoding.GetString(new[] { (byte)g.Code }) : ((char)g.Code).ToString();
            // An undefined byte decodes to '?' or U+FFFD: never let it overwrite the real glyph of that character.
            if (text.Length != 1 || text[0] == '\uFFFD' || text[0] == '?' && g.Code != '?' || !mapped.Add(text[0])) continue;
            int index = text[0];
            file.SetGlyphAdvance(0, px, index, new Vector2(g.Advance * factor, 0));
            file.SetGlyphOffset(0, cache, index, new Vector2(-g.OriginX * factor, -g.OriginY * factor));
            file.SetGlyphSize(0, cache, index, new Vector2(g.Width * factor, g.Height * factor));
            file.SetGlyphUVRect(0, cache, index, new Rect2(gx, gy, g.Width * factor, g.Height * factor));
            file.SetGlyphTextureIdx(0, cache, index, 0);
        }
        return Bitmaps[key] = file;
    }
}
