using System;
using System.Globalization;

namespace OniNextgen.Game.Controls;

/// <summary>What kind of input a binding names (none: the slot is empty).</summary>
public enum BindingKind { None, Key, MouseButton, PadButton, PadAxis }

/// <summary>
/// One input bound to an action (milestone 6, the ruling "Rebindable actions"): a key by Godot's physical key code, a
/// mouse button, a gamepad button, or one direction of a gamepad axis (<see cref="AxisSign"/> −1 or +1; a trigger is
/// +1). Codes are Godot's integer values of <c>Key</c>, <c>MouseButton</c>, <c>JoyButton</c> and <c>JoyAxis</c>
/// (<see cref="ActionCatalog"/> names the ones the defaults use). Stored as text: <c>key:87</c>, <c>mouse:2</c>,
/// <c>padbutton:0</c>, <c>padaxis:1:-1</c>, empty for none. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public readonly record struct InputBinding(BindingKind Kind, int Code, int AxisSign = 0)
{
    public static readonly InputBinding None = default;

    public static InputBinding OfKey(int keyCode) => new(BindingKind.Key, keyCode);

    public static InputBinding OfMouse(int button) => new(BindingKind.MouseButton, button);

    public static InputBinding OfPadButton(int button) => new(BindingKind.PadButton, button);

    /// <summary>Axis <paramref name="axis"/> pushed towards <paramref name="sign"/> (negative: −1, else +1).</summary>
    public static InputBinding OfPadAxis(int axis, int sign) => new(BindingKind.PadAxis, axis, sign < 0 ? -1 : 1);

    public bool IsNone => Kind == BindingKind.None;

    /// <summary>A gamepad input (it belongs in the pad column; keys and mouse buttons in the two keyboard/mouse columns).</summary>
    public bool IsPad => Kind is BindingKind.PadButton or BindingKind.PadAxis;

    public string Encode() => Kind switch
    {
        BindingKind.Key => "key:" + Number(Code),
        BindingKind.MouseButton => "mouse:" + Number(Code),
        BindingKind.PadButton => "padbutton:" + Number(Code),
        BindingKind.PadAxis => "padaxis:" + Number(Code) + (AxisSign < 0 ? ":-1" : ":+1"),
        _ => "",
    };

    /// <summary>The binding <paramref name="text"/> stores (surrounding spaces ignored; empty = none); <see cref="FormatException"/> for anything else.</summary>
    public static InputBinding Decode(string text)
    {
        string t = text.Trim();
        if (t.Length == 0) return None;
        var parts = t.Split(':');
        return (parts[0], parts.Length) switch
        {
            ("key", 2) => OfKey(Positive(parts[1], t)),
            ("mouse", 2) => OfMouse(Positive(parts[1], t)),
            ("padbutton", 2) => OfPadButton(Natural(parts[1], t)),
            ("padaxis", 3) => OfPadAxis(Natural(parts[1], t), parts[2] switch
            {
                "+1" or "1" => 1,
                "-1" => -1,
                _ => throw new FormatException($"'{t}': an axis direction is +1 or -1"),
            }),
            _ => throw new FormatException($"'{t}' is not an input (key:N, mouse:N, padbutton:N, padaxis:N:±1)"),
        };
    }

    public override string ToString() => IsNone ? "none" : Encode();

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static int Natural(string digits, string text) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value
            : throw new FormatException($"'{text}': '{digits}' is not a number");

    private static int Positive(string digits, string text) =>
        Natural(digits, text) is > 0 and var value ? value : throw new FormatException($"'{text}': the code must be above 0");
}
