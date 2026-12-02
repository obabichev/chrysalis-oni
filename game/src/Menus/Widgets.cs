using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// A widget of a <see cref="MenuScreen"/>: a control placed from its virtual rectangle and drawn by <see cref="UiSkin"/>
/// at the screen's scale. It owns one menu item (a list owns one per row); the mouse over it focuses its item and a
/// left click activates it (through the canvas, as a key would). Labels are string-table keys (<see cref="Strings"/>).
/// </summary>
public abstract partial class MenuWidget : Control
{
    protected MenuWidget(string itemId, int row, int column = 0)
    {
        ItemId = itemId;
        Row = row;
        Column = column;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
    }

    public string ItemId { get; }
    public int Row { get; }
    public int Column { get; }
    public bool Enabled { get; private set; } = true;
    public MenuScreen Screen { get; internal set; } = null!;
    public Rect2 Virtual { get; internal set; }

    protected float S => Screen.UiScale;

    protected bool Focused => Screen.IsFocused(ItemId);

    /// <summary>Takes Left/Right as a value change.</summary>
    public virtual bool Adjustable => false;

    public virtual IEnumerable<MenuItem> Items => new[] { new MenuItem(ItemId, Row, Column, Enabled, Adjustable) };

    public virtual bool Owns(string itemId) => itemId == ItemId;

    public virtual void SetEnabled(string itemId, bool enabled) => Enabled = enabled;

    public virtual void Activate(string itemId) { }

    public virtual void Adjust(string itemId, int delta) { }

    /// <summary><paramref name="itemId"/> (one of this widget's) took the focus: a scrolling widget brings it into view.</summary>
    public virtual void Reveal(string itemId) { }

    /// <summary>The item under <paramref name="local"/> (a list's row), or null.</summary>
    protected virtual string? ItemAt(Vector2 local) => ItemId;

    /// <summary>A left click at <paramref name="local"/>; by default it activates the item under it.</summary>
    protected virtual void Clicked(string itemId, Vector2 local) => Screen.ClickItem(itemId);

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse || ItemAt(mouse.Position) is not { } item) return;
        if (e is InputEventMouseMotion) Screen.HoverItem(item);
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && Screen.WidgetOf(item) is { } owner && owner.Enabled)
            Clicked(item, mouse.Position);
    }

    /// <summary>
    /// The background of a setting row: a faint band, lit with a frame and the focus marker when focused, and the label
    /// at the left; returns the label's colour for the value drawn by the caller.
    /// </summary>
    protected Color DrawRow(string label)
    {
        var rect = new Rect2(Vector2.Zero, Size);
        bool focused = Focused;
        var cut = UiSkin.Cut * 0.5f * S;
        DrawColoredPolygon(UiSkin.CutRect(rect, 0, 0, cut, cut), focused ? UiSkin.ButtonFocused with { A = 0.45f } : new Color(0.06f, 0.14f, 0.27f, 0.35f));
        if (focused)
        {
            DrawPolyline(Closed(UiSkin.CutRect(rect.Grow(-0.5f), 0, 0, cut, cut)), UiSkin.Frame, Math.Max(1, S), true);
            UiSkin.DrawMarker(this, new Vector2(-8 * S, Size.Y / 2), S, UiSkin.Text);
        }
        var color = !Enabled ? UiSkin.TextDisabled : focused ? UiSkin.TextFocused : UiSkin.Text;
        // The label never runs into the value (milestone 6 Task 12: the four-shape screenshots): it shrinks to the space
        // left of the value box.
        int size = UiSkin.FitSize(label, UiSkin.FontSize(18, S), ValueBox.Position.X - 24 * S, bold: true);
        UiSkin.DrawTextIn(this, rect, label, size, color, HorizontalAlignment.Left, bold: true, pad: 16 * S);
        return color;
    }

    /// <summary>Where a setting row draws its value: the right 46% of the row.</summary>
    protected Rect2 ValueBox => new(new Vector2(Size.X * 0.54f, 0), new Vector2(Size.X * 0.46f - 16 * S, Size.Y));

    protected static Vector2[] Closed(Vector2[] points) => points.Append(points[0]).ToArray();
}

/// <summary>A push button: its label key, <see cref="Pressed"/> on accept or click. <see cref="Text"/> overrides the label.</summary>
public sealed partial class MenuButton : MenuWidget
{
    public MenuButton(string itemId, string labelKey, int row, int column = 0) : base(itemId, row, column) => LabelKey = labelKey;

    public string LabelKey { get; set; }

    /// <summary>Literal text instead of the label key (e.g. data the player made); null = the key's text.</summary>
    public string? Text { get; set; }

    /// <summary>A short note at the button's right end, smaller and dimmer than its label (the pause menu's "2 min ago"); null: none.</summary>
    public string? Detail
    {
        get => _detail;
        set
        {
            _detail = value;
            QueueRedraw();
        }
    }

    private string? _detail;

    public event Action? Pressed;

    public override void Activate(string itemId) => Pressed?.Invoke();

    public override void _Draw()
    {
        var look = !Enabled ? UiSkin.ButtonLook.Disabled : Focused ? UiSkin.ButtonLook.Focused : UiSkin.ButtonLook.Normal;
        UiSkin.DrawButton(this, new Rect2(Vector2.Zero, Size), Text ?? Strings.Get(LabelKey), look, S, _detail);
    }
}

/// <summary>A setting row with a value from <see cref="Min"/> to <see cref="Max"/> in steps of <see cref="Step"/> (Left/Right, or a click on the bar).</summary>
public sealed partial class Slider : MenuWidget
{
    private readonly Func<float, string> _format;

    public Slider(string itemId, string labelKey, int row, float min, float max, float step, float value, Func<float, string>? format = null,
        int column = 0)
        : base(itemId, row, column)
    {
        LabelKey = labelKey;
        Min = min;
        Max = max;
        Step = step;
        Value = Math.Clamp(value, min, max);
        _format = format ?? (v => $"{MathF.Round(v * 100)}%");
    }

    public string LabelKey { get; }
    public float Min { get; }
    public float Max { get; }
    public float Step { get; }
    public float Value { get; private set; }

    public event Action<float>? Changed;

    public override bool Adjustable => true;

    public override void Adjust(string itemId, int delta) => Set(MathF.Round((Value + delta * Step) / Step) * Step);

    public void Set(float value)
    {
        value = Math.Clamp(value, Min, Max);
        if (value == Value) return;
        Value = value;
        QueueRedraw();
        Changed?.Invoke(value);
    }

    protected override void Clicked(string itemId, Vector2 local)
    {
        Screen.HoverItem(itemId);
        var bar = Bar;
        if (!bar.Grow(6 * S).HasPoint(local)) return;
        float fraction = Math.Clamp((local.X - bar.Position.X) / bar.Size.X, 0, 1);
        Set(MathF.Round((Min + fraction * (Max - Min)) / Step) * Step);
        UiSounds.Accept();
    }

    private Rect2 Bar
    {
        get
        {
            var box = ValueBox;
            float h = 14 * S;
            return new Rect2(box.Position.X, (Size.Y - h) / 2, box.Size.X - 64 * S, h);
        }
    }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var bar = Bar;
        UiSkin.DrawBar(this, bar, (Value - Min) / (Max - Min), S, Focused);
        UiSkin.DrawTextIn(this, new Rect2(bar.End.X, 0, ValueBox.End.X - bar.End.X, Size.Y), _format(Value), UiSkin.FontSize(16, S), color,
            HorizontalAlignment.Right);
    }
}

/// <summary>A setting row that is on or off: accept, Left/Right or a click flips it.</summary>
public sealed partial class Toggle : MenuWidget
{
    public Toggle(string itemId, string labelKey, int row, bool value, int column = 0) : base(itemId, row, column)
    {
        LabelKey = labelKey;
        Value = value;
    }

    public string LabelKey { get; }
    public bool Value { get; private set; }

    public event Action<bool>? Changed;

    public override bool Adjustable => true;

    public override void Activate(string itemId) => Set(!Value);

    public override void Adjust(string itemId, int delta) => Set(!Value);

    public void Set(bool value)
    {
        if (value == Value) return;
        Value = value;
        QueueRedraw();
        Changed?.Invoke(value);
    }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var box = ValueBox;
        float side = 18 * S;
        var check = new Rect2(box.Position.X, (Size.Y - side) / 2, side, side);
        DrawRect(check, new Color(0, 0, 0, 0.6f));
        DrawRect(check, Focused ? UiSkin.FrameLight : UiSkin.Frame, false, Math.Max(1, S));
        if (Value) DrawRect(check.Grow(-4 * S), color);
        UiSkin.DrawTextIn(this, new Rect2(check.End.X + 12 * S, 0, box.End.X - check.End.X, Size.Y), Strings.Get(Value ? "menu.on" : "menu.off"),
            UiSkin.FontSize(16, S), color, HorizontalAlignment.Left);
    }
}

/// <summary>A setting row choosing one of several options (string-table keys, or literal text): Left/Right step, accept and a click go forward, wrapping.</summary>
public sealed partial class Choice : MenuWidget
{
    private readonly IReadOnlyList<string> _options;
    private readonly bool _keys;

    /// <param name="optionsAreKeys">The options are string-table keys (else they are shown as they are, e.g. "1920 × 1080").</param>
    public Choice(string itemId, string labelKey, int row, IReadOnlyList<string> options, int index, bool optionsAreKeys = true) : base(itemId, row)
    {
        LabelKey = labelKey;
        _options = options;
        _keys = optionsAreKeys;
        Index = Math.Clamp(index, 0, Math.Max(0, options.Count - 1));
    }

    public string LabelKey { get; }
    public int Index { get; private set; }

    public event Action<int>? Changed;

    /// <summary>Shows option <paramref name="index"/> chosen elsewhere (Alt+Enter's window mode) without raising <see cref="Changed"/>.</summary>
    public void Show(int index)
    {
        index = Math.Clamp(index, 0, Math.Max(0, _options.Count - 1));
        if (index == Index) return;
        Index = index;
        QueueRedraw();
    }

    public override bool Adjustable => true;

    public override void Activate(string itemId) => Adjust(itemId, 1);

    public override void Adjust(string itemId, int delta)
    {
        if (_options.Count < 2) return;
        Index = (Index + delta + _options.Count) % _options.Count;
        QueueRedraw();
        Changed?.Invoke(Index);
    }

    protected override void Clicked(string itemId, Vector2 local)
    {
        Screen.HoverItem(itemId);
        if (local.X < ValueBox.Position.X) return;
        Adjust(itemId, local.X < ValueBox.Position.X + ValueBox.Size.X / 2 ? -1 : 1);
        UiSounds.Accept();
    }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var box = ValueBox;
        string text = _options.Count == 0 ? "" : _keys ? Strings.Get(_options[Index]) : _options[Index];
        int size = UiSkin.FontSize(16, S);
        UiSkin.DrawTextIn(this, box, text, size, color, HorizontalAlignment.Center);
        float arrow = 6 * S, y = Size.Y / 2;
        var tint = Focused ? UiSkin.FrameLight : UiSkin.Frame;
        DrawColoredPolygon(new[] { new Vector2(box.Position.X, y), new Vector2(box.Position.X + arrow, y - arrow), new Vector2(box.Position.X + arrow, y + arrow) }, tint);
        DrawColoredPolygon(new[] { new Vector2(box.End.X, y), new Vector2(box.End.X - arrow, y + arrow), new Vector2(box.End.X - arrow, y - arrow) }, tint);
    }
}

/// <summary>
/// A controls row: the action's label and its three inputs (keyboard/mouse primary and secondary, gamepad) as text
/// (the widget test screen). The Controls tab's rows, with a focus and a capture per cell, are <see cref="ControlsTab"/>.
/// </summary>
public sealed partial class KeyBindRow : MenuWidget
{
    public KeyBindRow(string itemId, string labelKey, int row, IReadOnlyList<string> inputs) : base(itemId, row)
    {
        LabelKey = labelKey;
        Inputs = inputs;
    }

    public string LabelKey { get; }
    public IReadOnlyList<string> Inputs { get; set; }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var box = ValueBox;
        float gap = 8 * S, width = (box.Size.X - 2 * gap) / 3;
        for (int i = 0; i < 3; i++)
        {
            var cell = new Rect2(box.Position.X + i * (width + gap), 5 * S, width, Size.Y - 10 * S);
            DrawRect(cell, new Color(0, 0, 0, 0.55f));
            DrawRect(cell, UiSkin.FrameDark, false, Math.Max(1, S));
            string text = i < Inputs.Count ? Inputs[i] : "";
            UiSkin.DrawTextIn(this, cell, text.Length > 0 ? text : "—", UiSkin.FontSize(15, S), text.Length > 0 ? color : UiSkin.TextDisabled);
        }
    }
}

/// <summary>
/// A scrolling list of rows (slots, levels, autosaves): one item per row (<c>prefix + index</c>), <see cref="VisibleRows"/>
/// shown at a time; the focused row is kept in view and the mouse wheel scrolls.
/// </summary>
public sealed partial class MenuList : MenuWidget
{
    private IReadOnlyList<(string Text, string? Detail, bool Enabled)> _rows = Array.Empty<(string, string?, bool)>();
    private int _first;

    public MenuList(string prefix, int row, int visibleRows) : base(prefix, row) => VisibleRows = visibleRows;

    public int VisibleRows { get; set; }

    /// <summary>When above 0, a row's text keeps to this share of its width and its detail to the rest, shrinking to fit.</summary>
    public float TextShare { get; set; }

    /// <summary>Left/Right on a row go to the screen's <see cref="MenuScreen.Adjusted"/> (a page beside the list scrolls).</summary>
    public bool RowsAdjustable { get; init; }

    /// <summary>The rows' text (shown as given), detail (dimmer, at the right) and whether each can be chosen.</summary>
    public IReadOnlyList<(string Text, string? Detail, bool Enabled)> Rows
    {
        get => _rows;
        set
        {
            _rows = value;
            _first = Math.Clamp(_first, 0, Math.Max(0, value.Count - VisibleRows));
            QueueRedraw();
        }
    }

    /// <summary>The row an item id names, or −1.</summary>
    public int IndexOf(string itemId) =>
        itemId.StartsWith(ItemId, StringComparison.Ordinal) && int.TryParse(itemId[ItemId.Length..], out int i) && i < _rows.Count ? i : -1;

    public string IdOf(int index) => ItemId + index;

    public event Action<int>? Chosen;

    public override IEnumerable<MenuItem> Items => _rows.Select((r, i) => new MenuItem(IdOf(i), Row + i, 0, r.Enabled, RowsAdjustable));

    public override bool Owns(string itemId) => IndexOf(itemId) >= 0;

    public override void SetEnabled(string itemId, bool enabled)
    {
        int i = IndexOf(itemId);
        if (i < 0) return;
        var rows = _rows.ToList();
        rows[i] = rows[i] with { Enabled = enabled };
        _rows = rows;
    }

    public override void Activate(string itemId)
    {
        int i = IndexOf(itemId);
        if (i >= 0 && _rows[i].Enabled) Chosen?.Invoke(i);
    }

    public override void Reveal(string itemId) => EnsureVisible(itemId);

    /// <summary>Scrolls so that <paramref name="itemId"/> (a row of this list) is shown.</summary>
    public void EnsureVisible(string? itemId)
    {
        int i = itemId is null ? -1 : IndexOf(itemId);
        if (i < 0) return;
        if (i < _first) _first = i;
        else if (i >= _first + VisibleRows) _first = i - VisibleRows + 1;
        QueueRedraw();
    }

    private float RowHeight => Size.Y / VisibleRows;

    protected override string? ItemAt(Vector2 local)
    {
        int i = _first + (int)(local.Y / RowHeight);
        return i >= 0 && i < _rows.Count && local.Y >= 0 ? IdOf(i) : null;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            int step = wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
            _first = Math.Clamp(_first + step, 0, Math.Max(0, _rows.Count - VisibleRows));
            QueueRedraw();
            AcceptEvent();
            return;
        }
        base._GuiInput(e);
    }

    public override void _Draw()
    {
        float h = RowHeight, gap = 4 * S;
        for (int k = 0; k < VisibleRows && _first + k < _rows.Count; k++)
        {
            int i = _first + k;
            var (text, detail, enabled) = _rows[i];
            var rect = new Rect2(0, k * h + gap / 2, Size.X, h - gap);
            bool focused = Screen.IsFocused(IdOf(i));
            var look = !enabled ? UiSkin.ButtonLook.Disabled : focused ? UiSkin.ButtonLook.Focused : UiSkin.ButtonLook.Normal;
            UiSkin.DrawButton(this, rect, "", look, S);
            var color = !enabled ? UiSkin.TextDisabled : focused ? UiSkin.TextFocused : UiSkin.Text;
            int textSize = UiSkin.FontSize(18, S), detailSize = UiSkin.FontSize(15, S);
            if (TextShare > 0)
            {
                textSize = UiSkin.FitSize(text, textSize, Size.X * TextShare - 24 * S, bold: true);
                if (detail is not null) detailSize = UiSkin.FitSize(detail, detailSize, Size.X * (1 - TextShare) - 30 * S);
            }
            UiSkin.DrawTextIn(this, rect, text, textSize, color, HorizontalAlignment.Left, bold: true, pad: 18 * S);
            if (detail is not null)
                UiSkin.DrawTextIn(this, rect, detail, detailSize, enabled ? UiSkin.Accent : UiSkin.TextDisabled, HorizontalAlignment.Right,
                    pad: 24 * S);
        }
        // The scroll position: a thin bar at the right when not every row fits.
        if (_rows.Count > VisibleRows)
        {
            float track = Size.Y, bar = track * VisibleRows / _rows.Count, at = track * _first / _rows.Count;
            DrawRect(new Rect2(Size.X + 6 * S, at, 3 * S, bar), UiSkin.Frame);
        }
    }
}

/// <summary>
/// A yes/no dialog over the screen below it (<see cref="Ask"/>): its title and text are string-table keys; Yes closes it
/// and runs the action, No or Back close it (and run the optional one).
/// </summary>
public sealed partial class Confirm : MenuScreen
{
    private const float Width = 620, Height = 260;
    private readonly string _titleKey, _bodyKey;
    private readonly object[] _bodyArgs;
    private readonly Action _yes;
    private readonly Action? _no;
    private readonly bool _single;

    private Confirm(string titleKey, string bodyKey, Action yes, Action? no, object[] bodyArgs, bool single = false)
    {
        _titleKey = titleKey;
        _bodyKey = bodyKey;
        _yes = yes;
        _no = no;
        _bodyArgs = bodyArgs;
        _single = single;
        var origin = new Vector2((MenuLayout.Width - Width) / 2, (MenuLayout.Height - Height) / 2);
        if (single)
        {
            // A message with one OK button (Back closes it too).
            Add(new MenuButton("ok", "confirm.ok", 0, 0), new Rect2(origin + new Vector2((Width - 220) / 2, Height - 76), new Vector2(220, 46))).Pressed +=
                () => Canvas?.Pop();
            return;
        }
        Add(new MenuButton("yes", "confirm.yes", 0, 0), new Rect2(origin + new Vector2(70, Height - 76), new Vector2(220, 46))).Pressed += () =>
        {
            Canvas?.Pop();
            _yes();
        };
        Add(new MenuButton("no", "confirm.no", 0, 1), new Rect2(origin + new Vector2(Width - 290, Height - 76), new Vector2(220, 46))).Pressed += () =>
        {
            Canvas?.Pop();
            _no?.Invoke();
        };
    }

    /// <summary>A dialog asking <paramref name="bodyKey"/> (formatted with <paramref name="bodyArgs"/>) under the title <paramref name="titleKey"/>; push it on the canvas.</summary>
    public static Confirm Ask(string titleKey, string bodyKey, Action yes, Action? no = null, params object[] bodyArgs) =>
        new(titleKey, bodyKey, yes, no, bodyArgs);

    /// <summary>A message <paramref name="bodyKey"/> (formatted with <paramref name="bodyArgs"/>) under <paramref name="titleKey"/> with one OK button; push it on the canvas.</summary>
    public static Confirm Tell(string titleKey, string bodyKey, params object[] bodyArgs) => new(titleKey, bodyKey, () => { }, null, bodyArgs, single: true);

    public override bool Overlay => true;

    public override string? InitialFocus => _single ? "ok" : "no";

    public override MenuPage BuildPage() => Page("confirm");

    public override void Dismissed() => _no?.Invoke();

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.55f));
        var panel = ToWindow(new Rect2((MenuLayout.Width - Width) / 2, (MenuLayout.Height - Height) / 2, Width, Height));
        UiSkin.DrawPanel(this, panel, UiScale, focused: true);
        UiSkin.DrawText(this, panel.Position + new Vector2(Width / 2, 28) * UiScale, Strings.Get(_titleKey), UiSkin.FontSize(26, UiScale), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        string body = _bodyArgs.Length > 0 ? Strings.Format(_bodyKey, _bodyArgs) : Strings.Get(_bodyKey);
        var lines = body.Split('\n');
        for (int i = 0; i < lines.Length; i++)
            UiSkin.DrawText(this, panel.Position + new Vector2(Width / 2, 84 + 26 * i) * UiScale, lines[i], UiSkin.FontSize(18, UiScale), UiSkin.Accent,
                HorizontalAlignment.Center);
    }
}
