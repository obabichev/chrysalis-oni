using System;
using Godot;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// Alt+Enter, the fixed full-screen switch (tester feedback; not rebindable), anywhere: menus, play, pauses. Main adds it as
/// the scene root's last child, so its <see cref="_Input"/> runs before every other node's (Godot sends input to the nodes
/// in reverse tree order): the whole Alt+Enter event is taken (<see cref="VideoOptions.IsFullScreenKey"/>), so it never
/// also accepts a menu item or skips a cutscene; Enter without Alt passes untouched.
/// </summary>
public sealed partial class FullScreenKey : Node
{
    private readonly Action _toggle;

    public FullScreenKey() : this(() => { }) { }

    public FullScreenKey(Action toggle)
    {
        _toggle = toggle;
        Name = GodotNames.Of("FullScreenKey");
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey key) return;
        bool enter = key.Keycode is Key.Enter or Key.KpEnter || key.PhysicalKeycode is Key.Enter or Key.KpEnter;
        if (!VideoOptions.IsFullScreenKey(enter, key.AltPressed, key.CtrlPressed, key.MetaPressed)) return;
        GetViewport().SetInputAsHandled();
        if (VideoOptions.TogglesFullScreen(enter, key.AltPressed, key.CtrlPressed, key.MetaPressed, key.Pressed, key.Echo)) _toggle();
    }
}
