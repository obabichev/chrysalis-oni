using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The controls page (the pause menu's "Controls"; our own text): every player action with its current inputs (the
/// player's bindings, milestone 6 Task 9) — the keys and mouse buttons, and the gamepad's — in two columns; the look
/// (the mouse, the right stick) and the fixed pause (Esc, Start) are listed too, and Esc skips as well as the skip's own
/// inputs. Over Play it dims the frozen game instead of showing the menu background.
/// </summary>
public sealed partial class HelpScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(100, 40, 1080, 640);
    private const float ColumnWidth = 500, RowStep = 34, Top = 150;

    private readonly bool _overPlay;
    private readonly InputBindings _bindings;

    public HelpScreen(bool overPlay, InputBindings bindings)
    {
        _overPlay = overPlay;
        _bindings = bindings;
        Add(new MenuButton("back", "help.back", 0), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 66, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    public override bool ShowsBackground => !_overPlay;

    public override MenuPage BuildPage() => Page("help");

    /// <summary>The rows: the label, the keys and mouse buttons, the pad's inputs.</summary>
    private static List<(string Label, string Keys, string Pad)> Rows(InputBindings bindings)
    {
        string Join(IEnumerable<InputBinding> inputs) => string.Join(", ", inputs.Where(b => !b.IsNone).Select(InputMapAdapter.Label));
        var rows = new List<(string, string, string)>();
        var look = ActionCatalog.Rebindable.Where(a => a.PadOnly).ToList();
        bool lookIsDefault = look.All(a => bindings.Get(a.Action, BindingColumn.Pad) == a.Pad);
        rows.Add((Strings.Get("help.look"), Strings.Get("input.mouse"),
            lookIsDefault ? Strings.Get("input.pad_right_stick") : Join(look.Select(a => bindings.Get(a.Action, BindingColumn.Pad)))));
        foreach (var action in ActionCatalog.Rebindable.Where(a => !a.PadOnly))
        {
            string keys = Join(new[] { bindings.Get(action.Action, BindingColumn.Primary), bindings.Get(action.Action, BindingColumn.Secondary) });
            if (action.Action == PlayInput.Skip) keys = keys.Length > 0 ? keys + ", " + Strings.Get("input.esc") : Strings.Get("input.esc");
            rows.Add((Strings.Get(action.LabelKey), keys, Join(new[] { bindings.Get(action.Action, BindingColumn.Pad) })));
        }
        rows.Add((Strings.Get("help.pause"), Strings.Get("input.esc"), Strings.Get("input.pad_start")));
        rows.Add((Strings.Get("help.fullscreen"), Strings.Get("input.alt_enter"), ""));   // fixed, not rebindable
        return rows;
    }

    public override void _Draw()
    {
        float s = UiScale;
        if (_overPlay) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.75f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 22) * s, Strings.Get("help.title"), UiSkin.FontSize(32, s),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
        DrawRows(this, _bindings, Top - 32, PanelRect.End.Y - 70);
    }

    /// <summary>
    /// The two columns of bindings between virtual heights <paramref name="top"/> (the column headers) and
    /// <paramref name="bottom"/>, on any screen with the safe-area scale (this page and the pause screen's Help tab).
    /// </summary>
    public static void DrawRows(MenuScreen screen, InputBindings bindings, float top, float bottom)
    {
        float s = screen.UiScale;
        var rows = Rows(bindings);
        int perColumn = (rows.Count + 1) / 2;
        float first = top + 32, step = Mathf.Min(RowStep, (bottom - first) / perColumn);
        for (int column = 0; column < 2; column++)
        {
            float x = 130 + column * (ColumnWidth + 30);
            UiSkin.DrawText(screen, screen.ToWindow(new Rect2(x + 200, top, 0, 0)).Position, Strings.Get("help.column.keys"), UiSkin.FontSize(14, s), UiSkin.TextDisabled);
            UiSkin.DrawText(screen, screen.ToWindow(new Rect2(x + 380, top, 0, 0)).Position, Strings.Get("help.column.pad"), UiSkin.FontSize(14, s), UiSkin.TextDisabled);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            var (label, keys, pad) = rows[i];
            float x = 130 + (i / perColumn) * (ColumnWidth + 30), y = first + (i % perColumn) * step;
            UiSkin.DrawText(screen, screen.ToWindow(new Rect2(x, y, 0, 0)).Position, label, UiSkin.FitSize(label, UiSkin.FontSize(16, s), 190 * s, bold: true),
                UiSkin.Text, bold: true);
            UiSkin.DrawText(screen, screen.ToWindow(new Rect2(x + 200, y, 0, 0)).Position, keys, UiSkin.FitSize(keys, UiSkin.FontSize(16, s), 172 * s), UiSkin.Accent);
            UiSkin.DrawText(screen, screen.ToWindow(new Rect2(x + 380, y, 0, 0)).Position, pad, UiSkin.FitSize(pad, UiSkin.FontSize(16, s), 120 * s), UiSkin.Accent);
        }
    }
}
