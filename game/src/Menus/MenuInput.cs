using System.Collections.Generic;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The fixed menu inputs (the ruling "Menu navigation inputs"; never in the rebinding list): the arrow keys, the D-pad
/// and the left stick move; Enter, Space and the pad's A accept; Esc and the pad's B go back; Shift+Tab / Tab and the
/// pad's shoulder buttons change tabs. The mouse is handled by the widgets themselves (hover focuses, a click accepts,
/// the wheel scrolls a list). Keys are physical, like Play's. Held arrow keys repeat (the OS key repeat); the stick
/// gives one step per push past half its travel. The pad inputs match every pad (milestone 6 Task 9: the device id a
/// pad gets is not always 0, e.g. after it was plugged in again).
/// </summary>
public static class MenuInput
{
    public const string Up = "menu_up", Down = "menu_down", Left = "menu_left", Right = "menu_right";
    public const string Accept = "menu_accept", Back = "menu_back", TabPrevious = "menu_tab_previous", TabNext = "menu_tab_next";

    /// <summary>How far the stick must move (0–1) to count as a push; it must come back under half of it to push again.</summary>
    public const float StickThreshold = 0.5f;

    private static readonly HashSet<(JoyAxis Axis, int Sign)> StickHeld = new();

    public static void Register()
    {
        Add(Up, new[] { Key.Up }, JoyButton.DpadUp);
        Add(Down, new[] { Key.Down }, JoyButton.DpadDown);
        Add(Left, new[] { Key.Left }, JoyButton.DpadLeft);
        Add(Right, new[] { Key.Right }, JoyButton.DpadRight);
        Add(Accept, new[] { Key.Enter, Key.KpEnter, Key.Space }, JoyButton.A);
        Add(Back, new[] { Key.Escape }, JoyButton.B);
        Add(TabNext, new[] { Key.Tab }, JoyButton.RightShoulder);
        Add(TabPrevious, System.Array.Empty<Key>(), JoyButton.LeftShoulder);
        if (InputMap.ActionGetEvents(TabPrevious).Count == 1)
            InputMap.ActionAddEvent(TabPrevious, new InputEventKey { PhysicalKeycode = Key.Tab, ShiftPressed = true });
    }

    /// <summary>The menu command of <paramref name="e"/>, or null (mouse events, releases, other keys).</summary>
    public static MenuCommand? Read(InputEvent e)
    {
        if (e is InputEventJoypadMotion motion) return Stick(motion);
        // Shift+Tab also matches the plain Tab action: the previous tab is asked first.
        if (e.IsActionPressed(TabPrevious)) return MenuCommand.PreviousTab;
        if (e.IsActionPressed(TabNext)) return MenuCommand.NextTab;
        if (e.IsActionPressed(Up, allowEcho: true)) return MenuCommand.Up;
        if (e.IsActionPressed(Down, allowEcho: true)) return MenuCommand.Down;
        if (e.IsActionPressed(Left, allowEcho: true)) return MenuCommand.Left;
        if (e.IsActionPressed(Right, allowEcho: true)) return MenuCommand.Right;
        if (e.IsActionPressed(Accept)) return MenuCommand.Accept;
        if (e.IsActionPressed(Back)) return MenuCommand.Back;
        return null;
    }

    /// <summary>The left stick: one command when an axis passes <see cref="StickThreshold"/>, re-armed when it falls back under half of it.</summary>
    private static MenuCommand? Stick(InputEventJoypadMotion motion)
    {
        if (motion.Axis is not (JoyAxis.LeftX or JoyAxis.LeftY)) return null;
        float value = motion.AxisValue;
        foreach (int sign in new[] { -1, 1 })
            if (sign * value < StickThreshold / 2) StickHeld.Remove((motion.Axis, sign));
        int pushed = value >= StickThreshold ? 1 : value <= -StickThreshold ? -1 : 0;
        if (pushed == 0 || !StickHeld.Add((motion.Axis, pushed))) return null;
        return (motion.Axis, pushed) switch
        {
            (JoyAxis.LeftY, -1) => MenuCommand.Up,
            (JoyAxis.LeftY, 1) => MenuCommand.Down,
            (JoyAxis.LeftX, -1) => MenuCommand.Left,
            _ => MenuCommand.Right,
        };
    }

    private static void Add(string action, Key[] keys, JoyButton button)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        foreach (var key in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = Controls.InputMapAdapter.AllDevices });
        // The left stick is read by Stick (with its own push threshold); the actions carry it for completeness.
        if (action is Up or Down)
            InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = action == Up ? -1 : 1, Device = Controls.InputMapAdapter.AllDevices });
        if (action is Left or Right)
            InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = action == Left ? -1 : 1, Device = Controls.InputMapAdapter.AllDevices });
    }
}
