using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Controls;

/// <summary>
/// The player's <see cref="InputBindings"/> in Godot's <see cref="InputMap"/> (milestone 6, the ruling "Rebindable
/// actions"): every rebindable action gets the events of its three slots — keys by physical key code (WASD stays put on
/// other layouts), mouse buttons, and pad buttons and axis directions on any pad (<see cref="AllDevices"/>). The moves
/// and the triggers count past <see cref="ActionDeadZone"/> (Godot rescales the travel past it); the <c>look_*</c>
/// actions keep no dead zone of their own (Play reads their raw strength and applies <see cref="PadLookMath"/>'s radial
/// one). A captured input (<see cref="FromEvent"/>) is a key or button press, or a stick or trigger pushed past half its
/// travel. <see cref="Label"/> names an input in our words: the keys with our names (Space, Shift, the arrows…), the
/// mouse buttons and every pad input (Xbox names); any other key by Godot's name for it.
/// </summary>
public static class InputMapAdapter
{
    /// <summary>Godot's device id that matches every pad (<c>InputMap.ALL_DEVICES</c>).</summary>
    public const int AllDevices = -1;

    /// <summary>The dead zone of the rebindable actions' pad axes (Godot's default for new actions; the ui_* actions use 0.5).</summary>
    public const float ActionDeadZone = 0.2f;

    /// <summary>How far a stick or trigger must move for a capture to take it.</summary>
    public const float CaptureThreshold = 0.5f;

    private static readonly BindingColumn[] Columns = { BindingColumn.Primary, BindingColumn.Secondary, BindingColumn.Pad };

    /// <summary>Rebuilds every rebindable action's events from <paramref name="bindings"/> (adding the actions the first time).</summary>
    public static void Apply(InputBindings bindings)
    {
        foreach (var info in ActionCatalog.Rebindable)
        {
            if (InputMap.HasAction(info.Action)) InputMap.ActionEraseEvents(info.Action);
            else InputMap.AddAction(info.Action, ActionDeadZone);   // look_* too: a resting stick is not "pressed" both ways
            foreach (var column in Columns)
                if (ToEvent(bindings.Get(info.Action, column)) is { } e)
                    InputMap.ActionAddEvent(info.Action, e);
        }
    }

    /// <summary>The input <paramref name="e"/> names for a capture: a press (not a key's repeat), or an axis past <see cref="CaptureThreshold"/>; else null.</summary>
    public static InputBinding? FromEvent(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false } key when (key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode) is var code && code != Key.None =>
            InputBinding.OfKey((int)code),
        InputEventMouseButton { Pressed: true } mouse when mouse.ButtonIndex != MouseButton.None => InputBinding.OfMouse((int)mouse.ButtonIndex),
        InputEventJoypadButton { Pressed: true } pad => InputBinding.OfPadButton((int)pad.ButtonIndex),
        InputEventJoypadMotion motion when Math.Abs(motion.AxisValue) >= CaptureThreshold => InputBinding.OfPadAxis((int)motion.Axis, Math.Sign(motion.AxisValue)),
        _ => null,
    };

    /// <summary>The input-map event of <paramref name="binding"/> (null for none).</summary>
    public static InputEvent? ToEvent(InputBinding binding) => binding.Kind switch
    {
        BindingKind.Key => new InputEventKey { PhysicalKeycode = (Key)binding.Code },
        BindingKind.MouseButton => new InputEventMouseButton { ButtonIndex = (MouseButton)binding.Code },
        BindingKind.PadButton => new InputEventJoypadButton { ButtonIndex = (JoyButton)binding.Code, Device = AllDevices },
        BindingKind.PadAxis => new InputEventJoypadMotion { Axis = (JoyAxis)binding.Code, AxisValue = binding.AxisSign, Device = AllDevices },
        _ => null,
    };

    /// <summary><paramref name="binding"/> in our words ("" for none).</summary>
    public static string Label(InputBinding binding) => binding.Kind switch
    {
        BindingKind.Key => KeyLabel((Key)binding.Code),
        BindingKind.MouseButton => binding.Code switch
        {
            ActionCatalog.MouseLeft => Strings.Get("input.mouse_left"),
            ActionCatalog.MouseRight => Strings.Get("input.mouse_right"),
            ActionCatalog.MouseMiddle => Strings.Get("input.mouse_middle"),
            ActionCatalog.MouseWheelUp => Strings.Get("input.wheel_up"),
            ActionCatalog.MouseWheelDown => Strings.Get("input.wheel_down"),
            _ => Strings.Format("input.mouse_n", binding.Code),
        },
        BindingKind.PadButton => binding.Code switch
        {
            ActionCatalog.PadA => Strings.Get("input.pad_a"),
            ActionCatalog.PadB => Strings.Get("input.pad_b"),
            ActionCatalog.PadX => Strings.Get("input.pad_x"),
            ActionCatalog.PadY => Strings.Get("input.pad_y"),
            ActionCatalog.PadBack => Strings.Get("input.pad_back"),
            ActionCatalog.PadStart => Strings.Get("input.pad_start"),
            ActionCatalog.PadLeftStick => Strings.Get("input.pad_l3"),
            ActionCatalog.PadRightStick => Strings.Get("input.pad_r3"),
            ActionCatalog.PadLeftShoulder => Strings.Get("input.pad_lb"),
            ActionCatalog.PadRightShoulder => Strings.Get("input.pad_rb"),
            ActionCatalog.PadDpadUp => Strings.Get("input.pad_dpad_up"),
            ActionCatalog.PadDpadDown => Strings.Get("input.pad_dpad_down"),
            ActionCatalog.PadDpadLeft => Strings.Get("input.pad_dpad_left"),
            ActionCatalog.PadDpadRight => Strings.Get("input.pad_dpad_right"),
            _ => Strings.Format("input.pad_button_n", binding.Code),
        },
        BindingKind.PadAxis => (binding.Code, binding.AxisSign) switch
        {
            (ActionCatalog.AxisLeftX, < 0) => Strings.Get("input.pad_ls_left"),
            (ActionCatalog.AxisLeftX, _) => Strings.Get("input.pad_ls_right"),
            (ActionCatalog.AxisLeftY, < 0) => Strings.Get("input.pad_ls_up"),
            (ActionCatalog.AxisLeftY, _) => Strings.Get("input.pad_ls_down"),
            (ActionCatalog.AxisRightX, < 0) => Strings.Get("input.pad_rs_left"),
            (ActionCatalog.AxisRightX, _) => Strings.Get("input.pad_rs_right"),
            (ActionCatalog.AxisRightY, < 0) => Strings.Get("input.pad_rs_up"),
            (ActionCatalog.AxisRightY, _) => Strings.Get("input.pad_rs_down"),
            (ActionCatalog.AxisTriggerLeft, > 0) => Strings.Get("input.pad_lt"),
            (ActionCatalog.AxisTriggerRight, > 0) => Strings.Get("input.pad_rt"),
            _ => Strings.Format("input.pad_axis_n", binding.Code + (binding.AxisSign < 0 ? "−" : "+")),
        },
        _ => "",
    };

    private static string KeyLabel(Key key) => key switch
    {
        Key.Space => Strings.Get("input.space"),
        Key.Shift => Strings.Get("input.shift"),
        Key.Ctrl => Strings.Get("input.ctrl"),
        Key.Alt => Strings.Get("input.alt"),
        Key.Capslock => Strings.Get("input.caps_lock"),
        Key.Tab => Strings.Get("input.tab"),
        Key.Enter => Strings.Get("input.enter"),
        Key.KpEnter => Strings.Get("input.kp_enter"),
        Key.Escape => Strings.Get("input.esc"),
        Key.Up => Strings.Get("input.key_up"),
        Key.Down => Strings.Get("input.key_down"),
        Key.Left => Strings.Get("input.key_left"),
        Key.Right => Strings.Get("input.key_right"),
        _ => OS.GetKeycodeString(key),
    };
}
