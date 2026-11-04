using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Controls;

/// <summary>
/// A rebindable action (the ruling "Rebindable actions"): its input-map name, its label in our string table
/// (<c>action.&lt;name&gt;</c>), whether the game needs it on the keyboard and mouse (<see cref="InputBindings.RequiredUnbound"/>),
/// and its defaults: two keyboard/mouse slots and one gamepad slot. A pad-only action (the right stick's look
/// directions) has no keyboard slots.
/// </summary>
public sealed record ActionInfo(string Action, string LabelKey, bool Required, InputBinding Primary, InputBinding Secondary, InputBinding Pad,
    bool PadOnly = false);

/// <summary>
/// The rebindable actions in the order the Controls tab lists them, with defaults equal to milestone 5a's keys (so the
/// checks see no change; Esc, which also skipped, is the fixed pause/back key now) and the ruling's pad layout (Xbox
/// names): left stick moves, right stick looks, A jump, B crouch, X punch, Y kick, RT fire, LT alternate fire, RB use,
/// LB swap, D-pad up hypo, down reload, left drop, right objective, L3 sprint, R3 walk, Back skip; Start is the fixed
/// pause. The fixed actions (never listed, never rebound) and the reserved keys (Esc, F2–F12 and the fixed keys of Play:
/// refused for any action) are here too. The integer codes are Godot's, as GodotSharp 4.7.2 defines <c>Key</c>, <c>MouseButton</c>,
/// <c>JoyButton</c> and <c>JoyAxis</c> (read from the engine's assembly when this was written; the tests pin them). Pure
/// C# (no Godot types) so the tests can compile it.
/// </summary>
public static class ActionCatalog
{
    // Godot Key values (physical key codes): letters are their ASCII capitals, Space 32.
    public const int KeyEscape = 4194305, KeyTab = 4194306, KeyEnter = 4194309, KeyKpEnter = 4194310;
    public const int KeyLeft = 4194319, KeyUp = 4194320, KeyRight = 4194321, KeyDown = 4194322;
    public const int KeyShift = 4194325, KeyCtrl = 4194326, KeyAlt = 4194328, KeyCapslock = 4194329;
    public const int KeyF1 = 4194332, KeyF12 = 4194343, KeySpace = 32;
    public const int KeyL = 76, KeyQuoteleft = 96, KeyB = 66, KeyG = 71, KeyX = 88, KeyP = 80;
    public const int KeyBracketLeft = 91, KeyBracketRight = 93, KeyMinus = 45, KeyEqual = 61, Key1 = 49, Key4 = 52;

    // Godot MouseButton values.
    public const int MouseLeft = 1, MouseRight = 2, MouseMiddle = 3, MouseWheelUp = 4, MouseWheelDown = 5;

    // Godot JoyButton values (SDL's Xbox layout).
    public const int PadA = 0, PadB = 1, PadX = 2, PadY = 3, PadBack = 4, PadStart = 6, PadLeftStick = 7, PadRightStick = 8;
    public const int PadLeftShoulder = 9, PadRightShoulder = 10, PadDpadUp = 11, PadDpadDown = 12, PadDpadLeft = 13, PadDpadRight = 14;

    // Godot JoyAxis values (sticks: −1 left/up, +1 right/down; triggers 0 to +1).
    public const int AxisLeftX = 0, AxisLeftY = 1, AxisRightX = 2, AxisRightY = 3, AxisTriggerLeft = 4, AxisTriggerRight = 5;

    /// <summary>Action names milestone 6 adds to the input map (H as an action; the right stick; the fixed pause).</summary>
    public const string Info = "info", HudHelp = "hud_help", LookLeft = "look_left", LookRight = "look_right", LookUp = "look_up", LookDown = "look_down",
        Pause = "pause";

    private static InputBinding K(int code) => InputBinding.OfKey(code);

    private static InputBinding M(int button) => InputBinding.OfMouse(button);

    private static InputBinding B(int button) => InputBinding.OfPadButton(button);

    private static InputBinding A(int axis, int sign) => InputBinding.OfPadAxis(axis, sign);

    private static ActionInfo Act(string action, bool required, InputBinding primary, InputBinding secondary, InputBinding pad) =>
        new(action, "action." + action, required, primary, secondary, pad);

    private static ActionInfo Look(string action, InputBinding pad) =>
        new(action, "action." + action, false, InputBinding.None, InputBinding.None, pad, PadOnly: true);

    private static readonly InputBinding None = InputBinding.None;

    public static IReadOnlyList<ActionInfo> Rebindable { get; } = new[]
    {
        Act("move_forward", true, K('W'), K(KeyUp), A(AxisLeftY, -1)),
        Act("move_back", true, K('S'), K(KeyDown), A(AxisLeftY, 1)),
        Act("move_left", true, K('A'), K(KeyLeft), A(AxisLeftX, -1)),
        Act("move_right", true, K('D'), K(KeyRight), A(AxisLeftX, 1)),
        Act("walk", false, K(KeyAlt), None, B(PadRightStick)),
        Act("sprint", false, K(KeyCapslock), None, B(PadLeftStick)),
        Act("jump", true, K(KeySpace), None, B(PadA)),
        Act("crouch", false, K(KeyShift), K('C'), B(PadB)),
        Act("punch", true, K('F'), None, B(PadX)),
        Act("kick", true, M(MouseRight), None, B(PadY)),
        Act("fire", true, M(MouseLeft), None, A(AxisTriggerRight, 1)),
        Act("fire2", false, M(MouseMiddle), None, A(AxisTriggerLeft, 1)),
        Act("reload", false, K('R'), None, B(PadDpadDown)),
        Act("swap", false, K('Q'), None, B(PadLeftShoulder)),
        Act("drop_weapon", false, K('E'), None, B(PadDpadLeft)),
        Act("use", true, K(KeyCtrl), None, B(PadRightShoulder)),
        Act("hypo", false, K(KeyTab), None, B(PadDpadUp)),
        Act("objective", false, K('O'), None, B(PadDpadRight)),
        Act(Info, false, K(KeyF1), None, None),
        Act(HudHelp, false, K('H'), None, None),
        Act("camera_zoom_in", false, M(MouseWheelUp), None, None),
        Act("camera_zoom_out", false, M(MouseWheelDown), None, None),
        Act("skip", false, K(KeyEnter), K(KeyKpEnter), B(PadBack)),
        Look(LookLeft, A(AxisRightX, -1)),
        Look(LookRight, A(AxisRightX, 1)),
        Look(LookUp, A(AxisRightY, -1)),
        Look(LookDown, A(AxisRightY, 1)),
    };

    private static readonly Dictionary<string, ActionInfo> ByName = Rebindable.ToDictionary(a => a.Action);

    public static ActionInfo? Find(string action) => ByName.GetValueOrDefault(action);

    /// <summary>
    /// Never bound to a rebindable action: Esc (pause and back), F2–F12 (the developer keys, F5 and F10 in the Training
    /// Room, F12's screenshot), and the fixed keys that still act in a game from the menus (the final review): L (the
    /// labels), backquote (the script console), the Training Room's B, G, X, [, ], P, − and = (the weapon rack and the
    /// sparring keys), and 1–4 (the bookmarks, with the Developer tools setting).
    /// </summary>
    public static IReadOnlySet<int> ReservedKeys { get; } = new HashSet<int>(new[] { KeyEscape }
        .Concat(Enumerable.Range(KeyF1 + 1, KeyF12 - KeyF1))
        .Concat(new[] { KeyL, KeyQuoteleft, KeyB, KeyG, KeyX, KeyP, KeyBracketLeft, KeyBracketRight, KeyMinus, KeyEqual })
        .Concat(Enumerable.Range(Key1, Key4 - Key1 + 1)));

    /// <summary>
    /// Actions with fixed inputs, not in the Controls tab: respawn (F5), the weapon rack (B), the sparring keys (G, X, [,
    /// ], P, −, =), the labels (L), the script console (backquote) and the pause (Esc, the pad's Start).
    /// </summary>
    public static IReadOnlyList<string> FixedActions { get; } = new[]
    {
        "respawn", "test_heal", "weapon_rack", "spar_spawn", "spar_clear", "spar_previous", "spar_next", "spar_passive", "spar_calmer", "spar_fiercer",
        "labels", "script_console", Pause,
    };
}
