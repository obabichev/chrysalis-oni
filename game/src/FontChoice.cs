using System;

namespace OniNextgen.Game;

/// <summary>
/// R-OniFont's choice, without Godot types so the tests compile it: whether a system font lookup really found Tahoma
/// (fontconfig on Linux answers a request for Tahoma with a substitute such as DejaVuSans.ttf, which must not count),
/// and whether the bitmap Tahoma from the data is drawn.
/// </summary>
public static class FontChoice
{
    /// <summary>The path a system font lookup for "Tahoma" returned is a Tahoma file (Tahoma.ttf, tahomabd.ttf, …).</summary>
    public static bool IsTahoma(string? path) =>
        !string.IsNullOrEmpty(path) && path[(path.LastIndexOfAny(new[] { '/', '\\' }) + 1)..].StartsWith("tahoma", StringComparison.OrdinalIgnoreCase);

    /// <summary>The bitmap font is drawn when chosen or when the system has no Tahoma, and only if the data has fonts.</summary>
    public static bool UsesBitmap(bool classic, bool systemTahoma, int bitmapFonts) => (classic || !systemTahoma) && bitmapFonts > 0;
}
