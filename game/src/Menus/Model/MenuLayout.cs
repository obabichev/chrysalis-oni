using System;
using System.Numerics;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' virtual canvas (the ruling "Layout on a virtual canvas"): every screen is laid out in a 1280 × 720 safe
/// area, scaled uniformly by min(width / 1280, height / 720) (at least <see cref="MinScale"/>) and centred in the window;
/// 4:3 windows get bands above and below, ultrawide ones at the sides (the background fills them). Pure C# (no Godot
/// types) so the tests can compile it.
/// </summary>
public static class MenuLayout
{
    public const float Width = 1280, Height = 720, MinScale = 0.5f;

    /// <summary>Window pixels per virtual pixel, and the window position of the safe area's top-left corner.</summary>
    public static (float Scale, Vector2 Offset) Fit(Vector2 window)
    {
        float scale = Math.Max(MinScale, Math.Min(window.X / Width, window.Y / Height));
        return (scale, (window - new Vector2(Width, Height) * scale) / 2);
    }

    /// <summary>The virtual point under <paramref name="windowPoint"/> in a window of size <paramref name="window"/>.</summary>
    public static Vector2 ToVirtual(Vector2 windowPoint, Vector2 window)
    {
        var (scale, offset) = Fit(window);
        return (windowPoint - offset) / scale;
    }

    /// <summary>The window point of <paramref name="virtualPoint"/> (the inverse of <see cref="ToVirtual"/>).</summary>
    public static Vector2 ToWindow(Vector2 virtualPoint, Vector2 window)
    {
        var (scale, offset) = Fit(window);
        return offset + virtualPoint * scale;
    }
}
