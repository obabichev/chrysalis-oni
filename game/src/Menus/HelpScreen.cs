using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The controls page (the pause menu's "Controls"; our own text): every player action with its inputs, in two columns.
/// Until the rebinding of Task 9 these are the fixed keys of <see cref="PlayInput"/>; Task 9 builds the rows from the
/// current bindings. Over Play it dims the frozen game instead of showing the menu background.
/// </summary>
public sealed partial class HelpScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(100, 60, 1080, 600);

    /// <summary>The rows: an action's label key and its inputs (key names are ours: <c>input.*</c>, or the key's letter).</summary>
    private static readonly (string Label, Func<string> Inputs)[] Rows =
    {
        ("help.move", () => "W A S D, " + Strings.Get("input.arrows")),
        ("help.look", () => Strings.Get("input.mouse")),
        ("help.walk", () => Strings.Get("input.alt")),
        ("help.sprint", () => Strings.Get("input.caps_lock") + ", " + Strings.Get("input.double_forward")),
        ("help.jump", () => Strings.Get("input.space")),
        ("help.crouch", () => Strings.Get("input.shift") + ", C"),
        ("help.punch", () => "F"),
        ("help.kick", () => Strings.Get("input.mouse_right")),
        ("help.fire", () => Strings.Get("input.mouse_left")),
        ("help.alt_fire", () => Strings.Get("input.mouse_middle")),
        ("help.reload", () => "R"),
        ("help.swap", () => "Q"),
        ("help.drop", () => "E"),
        ("help.use", () => Strings.Get("input.ctrl")),
        ("help.hypo", () => Strings.Get("input.tab")),
        ("help.objective", () => "O"),
        ("help.hud_help", () => "H"),
        ("help.zoom", () => Strings.Get("input.wheel")),
        ("help.skip", () => Strings.Get("input.enter") + ", " + Strings.Get("input.esc")),
        ("help.pause", () => Strings.Get("input.esc") + ", " + Strings.Get("input.pad_start")),
    };

    private readonly bool _overPlay;

    public HelpScreen(bool overPlay)
    {
        _overPlay = overPlay;
        Add(new MenuButton("back", "help.back", 0), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 70, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    public override bool ShowsBackground => !_overPlay;

    public override MenuPage BuildPage() => Page("help");

    public override void _Draw()
    {
        float s = UiScale;
        if (_overPlay) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.75f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 24) * s, Strings.Get("help.title"), UiSkin.FontSize(32, s),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
        int perColumn = (Rows.Length + 1) / 2;
        for (int i = 0; i < Rows.Length; i++)
        {
            float x = 130 + (i / perColumn) * 530, y = 140 + (i % perColumn) * 38;
            UiSkin.DrawText(this, ToWindow(new Rect2(x, y, 0, 0)).Position, Strings.Get(Rows[i].Label), UiSkin.FontSize(18, s), UiSkin.Text, bold: true);
            UiSkin.DrawText(this, ToWindow(new Rect2(x + 250, y, 0, 0)).Position, Rows[i].Inputs(), UiSkin.FontSize(18, s), UiSkin.Accent);
        }
    }
}
