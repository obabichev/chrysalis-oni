using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Menus;

/// <summary>How the game's window is shown (<c>[video] mode</c>): a window, a borderless window over the whole screen, or exclusive full screen.</summary>
public enum WindowModeSetting { Windowed, Borderless, Fullscreen }

/// <summary>
/// The choices of the Video and Audio tabs (milestone 6, the rulings "Video" and "Subtitles"): window sizes that fit the
/// screen (16:9, 16:10, 4:3 and 21:9, plus the screen's own), the frame-rate limits, the gameplay camera's vertical
/// field of view and the subtitle size, with the clamps <c>Settings</c> applies to a hand-edited file. Pure C#
/// (no Godot types) so the tests can compile it.
/// </summary>
public static class VideoOptions
{
    /// <summary>The project's window size (<c>project.godot</c>'s viewport size): what <c>[video] width = 0</c> keeps.</summary>
    public const int DefaultWidth = 1600, DefaultHeight = 900;

    public const float MinFov = 50, MaxFov = 100, DefaultFov = 70;

    public const float MinSubtitleSize = 0.75f, MaxSubtitleSize = 1.5f;

    /// <summary>Frames per second at most; 0 = no limit.</summary>
    public static readonly int[] FrameRateLimits = { 0, 60, 120, 144, 240 };

    private static readonly (int Width, int Height)[] Common =
    {
        (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160),      // 16:9
        (1280, 800), (1440, 900), (1680, 1050), (1920, 1200), (2560, 1600),      // 16:10
        (1024, 768), (1280, 960), (1600, 1200),                                  // 4:3
        (2560, 1080), (3440, 1440),                                              // 21:9
    };

    /// <summary>
    /// The window sizes offered on a <paramref name="screenWidth"/> × <paramref name="screenHeight"/> screen: those of the
    /// list that fit it and the screen's own size, sorted by width then height, each once. An unknown screen (0 × 0: a
    /// headless run) gets the whole list.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> Resolutions(int screenWidth, int screenHeight)
    {
        bool known = screenWidth > 0 && screenHeight > 0;
        var sizes = Common.Where(s => !known || s.Width <= screenWidth && s.Height <= screenHeight).ToList();
        if (known) sizes.Add((screenWidth, screenHeight));
        return sizes.Distinct().OrderBy(s => s.Width).ThenBy(s => s.Height).ToList();
    }

    /// <summary>The index in <see cref="FrameRateLimits"/> nearest to <paramref name="fps"/> (0 or less: no limit).</summary>
    public static int FrameRateIndex(int fps)
    {
        if (fps <= 0) return 0;
        int best = 1;
        for (int i = 2; i < FrameRateLimits.Length; i++)
            if (Math.Abs(FrameRateLimits[i] - fps) < Math.Abs(FrameRateLimits[best] - fps)) best = i;
        return best;
    }

    public static float ClampFov(float degrees) => float.IsNaN(degrees) ? DefaultFov : Math.Clamp(degrees, MinFov, MaxFov);

    public static float ClampSubtitleSize(float size) => float.IsNaN(size) ? 1 : Math.Clamp(size, MinSubtitleSize, MaxSubtitleSize);

    /// <summary>The <c>[video] mode</c> value: <c>windowed</c>, <c>borderless</c>, <c>fullscreen</c>.</summary>
    public static string ModeName(WindowModeSetting mode) => mode switch
    {
        WindowModeSetting.Borderless => "borderless",
        WindowModeSetting.Fullscreen => "fullscreen",
        _ => "windowed",
    };

    /// <summary>
    /// The window mode when the settings name none (no settings file yet, or no <c>[video] mode</c> in it): borderless full
    /// screen for a player of an exported build (tester feedback: "the game has no full-screen mode"); a window for an editor
    /// run, a batch run, a run with <c>--settings=FILE</c> (every check) and a headless run, so checks, screenshots and FPS runs
    /// keep the window they always had.
    /// </summary>
    public static WindowModeSetting DefaultMode(bool exported, bool batch, bool settingsFileGiven, bool headless) =>
        exported && !batch && !settingsFileGiven && !headless ? WindowModeSetting.Borderless : WindowModeSetting.Windowed;

    /// <summary>Alt+Enter's switch: a window becomes borderless full screen; either full screen becomes a window.</summary>
    public static WindowModeSetting Toggled(WindowModeSetting mode) =>
        mode == WindowModeSetting.Windowed ? WindowModeSetting.Borderless : WindowModeSetting.Windowed;

    /// <summary>
    /// A key event is the fixed full-screen switch: Enter (or the keypad's) with Alt and neither Ctrl nor Meta (Cmd). Such
    /// an event, pressed, repeated or released, is taken whole, so it never also reaches a menu's accept or the skip key;
    /// it switches only when pressed and not a repeat (<see cref="TogglesFullScreen"/>). Enter without Alt is left alone.
    /// </summary>
    public static bool IsFullScreenKey(bool enter, bool alt, bool ctrl, bool meta) => enter && alt && !ctrl && !meta;

    public static bool TogglesFullScreen(bool enter, bool alt, bool ctrl, bool meta, bool pressed, bool echo) =>
        IsFullScreenKey(enter, alt, ctrl, meta) && pressed && !echo;

    /// <summary>A <c>[video] mode</c> value (any case, spaces ignored); anything unknown is a window.</summary>
    public static WindowModeSetting ParseMode(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "borderless" => WindowModeSetting.Borderless,
        "fullscreen" => WindowModeSetting.Fullscreen,
        _ => WindowModeSetting.Windowed,
    };
}
