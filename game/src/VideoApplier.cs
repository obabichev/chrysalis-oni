using Godot;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// Applies the video settings (milestone 6, the ruling "Video") to the window and the engine: the window mode
/// (windowed; borderless = Godot's full-screen window; fullscreen = exclusive full screen), the window's size (windowed
/// only, centred on its screen; 0 × 0 leaves the size as it is), vsync and <see cref="Engine.MaxFps"/>. Only what changed
/// since the last call is applied, so a volume change does not snap a window the player has resized. Main calls it at
/// start and on every <see cref="Settings.Changed"/> of an interactive run; batch runs never call it (screenshots and
/// FPS checks stay reproducible).
/// </summary>
public static class VideoApplier
{
    private static WindowModeSetting? _mode;
    private static (int Width, int Height)? _size;
    private static bool? _vsync;
    private static int? _maxFps;

    public static void Apply(Settings settings)
    {
        bool modeChanged = _mode != settings.WindowMode;
        if (modeChanged)
        {
            DisplayServer.WindowSetMode(settings.WindowMode switch
            {
                WindowModeSetting.Borderless => DisplayServer.WindowMode.Fullscreen,
                WindowModeSetting.Fullscreen => DisplayServer.WindowMode.ExclusiveFullscreen,
                _ => DisplayServer.WindowMode.Windowed,
            });
            _mode = settings.WindowMode;
        }
        var size = (settings.WindowWidth, settings.WindowHeight);
        if (settings.WindowMode == WindowModeSetting.Windowed && size.WindowWidth > 0 && (modeChanged || _size != size))
        {
            var window = new Vector2I(size.WindowWidth, size.WindowHeight);
            DisplayServer.WindowSetSize(window);
            var screen = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
            DisplayServer.WindowSetPosition(screen.Position + (screen.Size - window) / 2);
            _size = size;
        }
        if (_vsync != settings.Vsync)
        {
            DisplayServer.WindowSetVsyncMode(settings.Vsync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
            _vsync = settings.Vsync;
        }
        if (_maxFps != settings.MaxFps)
        {
            Engine.MaxFps = settings.MaxFps;
            _maxFps = settings.MaxFps;
        }
    }
}
