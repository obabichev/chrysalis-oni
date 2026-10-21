using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The UI font (the ruling "Text from the user's files", spec §7.2): a system font naming common Cyrillic-capable
/// families, with Godot's default font as the fallback, so the user's Windows-1251 (Russian) text shows without a font
/// file in the repository. <see cref="Missing"/> is the level-load glyph check.
/// </summary>
public static class UiFonts
{
    /// <summary>The families asked for, in order of preference.</summary>
    public static readonly string[] Families = { "Helvetica Neue", "Arial", "Segoe UI", "DejaVu Sans", "Noto Sans" };

    private static Font? _default, _bold;

    /// <summary>The UI font.</summary>
    public static Font Default => _default ??= Make(400);

    /// <summary>The bold UI font (headings).</summary>
    public static Font Bold => _bold ??= Make(700);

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
}
