using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The Controls tab's bindings (milestone 6, the rulings "Rebindable actions" and "Conflicts"; Review Focus 2 and 5): a
/// scrolling grid of every rebindable action in <see cref="ActionCatalog.Rebindable"/>'s order, <see cref="VisibleRows"/>
/// at a time, each with three cells — keys/mouse, the alternative, the gamepad — that are menu items of their own
/// (<c>bind.&lt;action&gt;.&lt;column&gt;</c>; the pad-only look actions have only the pad cell). Accept, a click or the pad's A
/// on a cell starts a capture (<see cref="MenuNavigator.BeginCapture"/>): the next key or mouse button (a keys cell), or
/// pad button or stick or trigger pushed past half way (the pad cell), is bound through <see cref="InputBindings.Bind"/>;
/// Esc or the pad's Start cancel; a reserved key (Esc, F1–F12, the fixed keys of Play: <see cref="ActionCatalog.ReservedKeys"/>) or an input of the other family is refused with a notice. A
/// conflict swaps (the notice names the other action, in red when that left it without any input of the family); the
/// empty cells of an action left without a family's input are framed in red. Every accepted change is saved at once
/// (<c>changed</c>). Leaving the tab or the screen (<see cref="Leave"/>) gives the required actions without a key their
/// defaults back. Unplugging the pad cancels a pad capture (the canvas, <see cref="MenuNavigator.DeviceLost"/>).
/// </summary>
public sealed partial class ControlsTab : MenuWidget
{
    public const int VisibleRows = 7;
    public const float HeaderHeight = 26, RowHeight = 34;

    /// <summary>The share of the width the action's label takes; the three cells share the rest.</summary>
    private const float LabelShare = 0.36f;

    private static readonly BindingColumn[] Columns = { BindingColumn.Primary, BindingColumn.Secondary, BindingColumn.Pad };
    private static readonly string[] ColumnKeys = { "controls.column.primary", "controls.column.secondary", "controls.column.pad" };

    private readonly InputBindings _bindings;
    private readonly Action<string?, bool> _notice;
    private readonly Action _changed;
    private int _first;

    /// <param name="notice">Shows a line under the tab (null clears it; true: in red).</param>
    /// <param name="changed">The bindings changed: store and apply them.</param>
    public ControlsTab(InputBindings bindings, int row, Action<string?, bool> notice, Action changed) : base("bind", row)
    {
        _bindings = bindings;
        _notice = notice;
        _changed = changed;
    }

    public static string IdOf(string action, BindingColumn column) => $"bind.{action}.{(int)column}";

    /// <summary>The action and column a cell's item id names.</summary>
    public static bool TryParse(string itemId, out ActionInfo action, out BindingColumn column)
    {
        action = null!;
        column = default;
        int dot = itemId.LastIndexOf('.');
        if (!itemId.StartsWith("bind.", StringComparison.Ordinal) || dot <= 5 || !int.TryParse(itemId[(dot + 1)..], out int c) || c is < 0 or > 2
            || ActionCatalog.Find(itemId[5..dot]) is not { } info)
            return false;
        action = info;
        column = (BindingColumn)c;
        return true;
    }

    private static bool CellEnabled(ActionInfo action, BindingColumn column) => !action.PadOnly || column == BindingColumn.Pad;

    public override IEnumerable<MenuItem> Items =>
        ActionCatalog.Rebindable.SelectMany((a, i) => Columns.Select(c => new MenuItem(IdOf(a.Action, c), Row + i, (int)c, Enabled && CellEnabled(a, c))));

    public override bool Owns(string itemId) => TryParse(itemId, out _, out _);

    /// <summary>Starts the capture of a cell: the next input of its family is bound to it.</summary>
    public override void Activate(string itemId)
    {
        if (Screen.Canvas is not { } canvas || !TryParse(itemId, out var action, out var column) || !CellEnabled(action, column)) return;
        canvas.Navigator.BeginCapture(itemId, pad: column == BindingColumn.Pad);
        _notice(Strings.Get(column == BindingColumn.Pad ? "controls.capture.pad" : "controls.capture.key"), false);
        Screen.Redraw();
    }

    public override void Reveal(string itemId)
    {
        int i = IndexOf(itemId);
        if (i < 0) return;
        if (i < _first) _first = i;
        else if (i >= _first + VisibleRows) _first = i - VisibleRows + 1;
        QueueRedraw();
    }

    /// <summary>An input while a capture runs (from the canvas through the screen); true when it was taken (everything but mouse motion).</summary>
    public bool Capture(InputEvent e)
    {
        if (Screen.Canvas?.Navigator is not { Capturing: true, CaptureItem: { } item } navigator || !TryParse(item, out var action, out var column)) return false;
        if (e is InputEventMouseMotion) return false;
        if (e is InputEventKey { Pressed: true, Echo: false } key && (key.PhysicalKeycode == Key.Escape || key.Keycode == Key.Escape)
            || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start })
        {
            navigator.EndCapture();
            _notice(null, false);
            UiSounds.Back();
            Screen.Redraw();
            return true;
        }
        if (InputMapAdapter.FromEvent(e) is not { } input) return true;   // a release, a key's repeat, a stick not yet half way
        navigator.EndCapture();
        var result = _bindings.Bind(action.Action, column, input);
        _notice(Describe(result, input), !result.Accepted || result.OtherLeftUnbound);
        if (result.Accepted)
        {
            UiSounds.Accept();
            _changed();
        }
        Screen.Redraw();
        return true;
    }

    /// <summary>
    /// Leaving the tab or the settings screen: every required action without a key or mouse button gets its defaults back
    /// (<see cref="InputBindings.RestoreRequired"/>, saved); the notice naming them, or null when none was missing.
    /// </summary>
    public string? Leave()
    {
        var restored = _bindings.RestoreRequired();
        if (restored.Count == 0) return null;
        _changed();
        string names = string.Join(", ", restored.Select(a => Strings.Get(ActionCatalog.Find(a)!.LabelKey)));
        GD.Print($"controls: restored the defaults of {string.Join(", ", restored)}");
        return Strings.Format("controls.notice.restored", names);
    }

    /// <summary>Every binding back to its default (after the confirmation), saved.</summary>
    public void ResetAll()
    {
        _bindings.ResetAll();
        _changed();
        _notice(Strings.Get("controls.notice.reset"), false);
        Screen.Redraw();
    }

    /// <summary>What a bind did, for the notice line (null: nothing to say).</summary>
    private static string? Describe(BindResult result, InputBinding input)
    {
        string name = InputMapAdapter.Label(input);
        if (!result.Accepted)
        {
            if (input.Kind == BindingKind.Key && ActionCatalog.ReservedKeys.Contains(input.Code)) return Strings.Format("controls.notice.reserved", name);
            return Strings.Get(input.IsPad ? "controls.notice.keyboard_only" : "controls.notice.pad_only");
        }
        if (result.SwappedWith is not { } other) return null;
        string otherLabel = Strings.Get(ActionCatalog.Find(other)!.LabelKey);
        return Strings.Format(result.OtherLeftUnbound ? "controls.notice.unbound" : "controls.notice.swapped", name, otherLabel);
    }

    /// <summary>The catalogue index of a cell's action, or −1.</summary>
    private static int IndexOf(string itemId)
    {
        if (!TryParse(itemId, out var action, out _)) return -1;
        for (int i = 0; i < ActionCatalog.Rebindable.Count; i++)
            if (ActionCatalog.Rebindable[i] == action) return i;
        return -1;
    }

    private Rect2 RowRect(int k) => new(0, (HeaderHeight + k * RowHeight) * S, Size.X - 14 * S, (RowHeight - 4) * S);

    private Rect2 CellRect(int k, int column)
    {
        var row = RowRect(k);
        float gap = 8 * S, left = row.Size.X * LabelShare, width = (row.Size.X - left - 2 * gap) / 3;
        return new Rect2(left + column * (width + gap), row.Position.Y + 2 * S, width, row.Size.Y - 4 * S);
    }

    protected override string? ItemAt(Vector2 local)
    {
        if (local.Y < HeaderHeight * S) return null;
        int k = (int)((local.Y - HeaderHeight * S) / (RowHeight * S)), i = _first + k;
        if (k >= VisibleRows || i >= ActionCatalog.Rebindable.Count) return null;
        var action = ActionCatalog.Rebindable[i];
        for (int c = 0; c < Columns.Length; c++)
            if (CellRect(k, c).HasPoint(local)) return IdOf(action.Action, Columns[c]);
        return IdOf(action.Action, action.PadOnly ? BindingColumn.Pad : BindingColumn.Primary);   // the label: its first cell
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            int step = wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
            _first = Math.Clamp(_first + step, 0, ActionCatalog.Rebindable.Count - VisibleRows);
            QueueRedraw();
            AcceptEvent();
            return;
        }
        base._GuiInput(e);
    }

    public override void _Draw()
    {
        float s = S;
        var unboundKeys = _bindings.Unbound(pad: false).ToHashSet();
        var unboundPad = _bindings.Unbound(pad: true).ToHashSet();
        var navigator = Screen.Canvas?.Navigator;
        string? capturing = navigator is { Capturing: true } ? navigator.CaptureItem : null;
        for (int c = 0; c < Columns.Length; c++)
        {
            var cell = CellRect(0, c);
            string title = Strings.Get(ColumnKeys[c]);
            UiSkin.DrawTextIn(this, new Rect2(cell.Position.X, 0, cell.Size.X, HeaderHeight * s), title, UiSkin.FitSize(title, UiSkin.FontSize(15, s), cell.Size.X),
                UiSkin.Accent);
        }
        var cut = UiSkin.Cut * 0.5f * s;
        for (int k = 0; k < VisibleRows && _first + k < ActionCatalog.Rebindable.Count; k++)
        {
            var action = ActionCatalog.Rebindable[_first + k];
            var row = RowRect(k);
            bool rowFocused = Columns.Any(c => Screen.IsFocused(IdOf(action.Action, c)));
            DrawColoredPolygon(UiSkin.CutRect(row, 0, 0, cut, cut), rowFocused ? UiSkin.ButtonFocused with { A = 0.35f } : new Color(0.06f, 0.14f, 0.27f, 0.35f));
            if (rowFocused) UiSkin.DrawMarker(this, new Vector2(-8 * s, row.Position.Y + row.Size.Y / 2), s, UiSkin.Text);
            bool flagged = unboundKeys.Contains(action.Action) || unboundPad.Contains(action.Action);
            string label = Strings.Get(action.LabelKey);
            float labelWidth = row.Size.X * LabelShare - 24 * s;
            UiSkin.DrawTextIn(this, new Rect2(row.Position, new Vector2(row.Size.X * LabelShare, row.Size.Y)), label,
                UiSkin.FitSize(label, UiSkin.FontSize(17, s), labelWidth, bold: true), flagged ? UiSkin.Danger : rowFocused ? UiSkin.TextFocused : UiSkin.Text,
                HorizontalAlignment.Left, bold: true, pad: 16 * s);
            for (int c = 0; c < Columns.Length; c++)
            {
                var column = Columns[c];
                var cell = CellRect(k, c);
                string id = IdOf(action.Action, column);
                if (!CellEnabled(action, column))
                {
                    DrawRect(cell, new Color(0, 0, 0, 0.25f));
                    continue;
                }
                bool focused = Screen.IsFocused(id), capture = capturing == id;
                var input = _bindings.Get(action.Action, column);
                bool missing = input.IsNone && (column == BindingColumn.Pad ? unboundPad : unboundKeys).Contains(action.Action);
                DrawRect(cell, capture ? UiSkin.ButtonFocused : focused ? UiSkin.Button : new Color(0, 0, 0, 0.55f));
                DrawRect(cell, missing ? UiSkin.Danger : focused || capture ? UiSkin.FrameLight : UiSkin.FrameDark, false, Math.Max(1, s));
                string text = capture ? "…" : input.IsNone ? "—" : InputMapAdapter.Label(input);
                var color = missing ? UiSkin.Danger : input.IsNone && !capture ? UiSkin.TextDisabled : focused || capture ? UiSkin.TextFocused : UiSkin.Text;
                UiSkin.DrawTextIn(this, cell, text, UiSkin.FitSize(text, UiSkin.FontSize(15, s), cell.Size.X - 8 * s), color);
            }
        }
        // The scroll position: a thin bar at the right.
        int count = ActionCatalog.Rebindable.Count;
        float top = HeaderHeight * s, track = VisibleRows * RowHeight * s;
        DrawRect(new Rect2(Size.X - 6 * s, top, 3 * s, track), new Color(UiSkin.FrameDark, 0.6f));
        DrawRect(new Rect2(Size.X - 6 * s, top + track * _first / count, 3 * s, track * VisibleRows / count), UiSkin.Frame);
    }
}
