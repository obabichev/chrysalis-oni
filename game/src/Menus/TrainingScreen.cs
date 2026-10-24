using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The Training Room (milestone 6, spec Done-when 6; the ruling "Training Room"): the levels to train in
/// (<see cref="TrainingRooms"/>: level 1 and every level reached in any slot), by our own titles; choosing one raises
/// <see cref="Chosen"/>, and the level is played without its scripts (nobody else in it) with the sandbox keys, which
/// the help lines under the list name. Quitting the level from the pause menu returns here. Back returns to the main menu.
/// </summary>
public sealed partial class TrainingScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 50, 1000, 620);
    private const int VisibleRows = 6;

    private readonly IReadOnlyList<int> _levels;
    private readonly MenuList _list;
    private readonly string? _focus;

    /// <param name="focus">The level to focus (the one just left), or null for the first.</param>
    public TrainingScreen(IReadOnlyList<int> levels, int? focus = null)
    {
        _levels = levels;
        _list = Add(new MenuList("entry", 0, VisibleRows), new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 100, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += index => Chosen?.Invoke(_levels[index]);
        Fill();
        int at = focus is { } level ? levels.ToList().IndexOf(level) : -1;
        _focus = at >= 0 ? _list.IdOf(at) : null;
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The level to train in.</summary>
    public event Action<int>? Chosen;

    public override string? InitialFocus => _focus;

    public override MenuPage BuildPage() => Page("training");

    public override void Refresh()
    {
        Fill();
        base.Refresh();
    }

    public override void _Ready()
    {
        base._Ready();
        if (_focus is not null) _list.EnsureVisible(_focus);
    }

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Get("training.title"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        DrawLine(Strings.Get("training.note"), 68, UiSkin.Accent);
        // The sandbox keys, under the list.
        DrawLine(Strings.Get("training.help_1"), 100 + VisibleRows * 58 + 14, UiSkin.Accent);
        DrawLine(Strings.Get("training.help_2"), 100 + VisibleRows * 58 + 40, UiSkin.Accent);
    }

    private void DrawLine(string text, float y, Color color)
    {
        float s = UiScale;
        int size = UiSkin.FitSize(text, UiSkin.FontSize(16, s), (PanelRect.Size.X - 80) * s);
        UiSkin.DrawText(this, ToWindow(PanelRect).Position + new Vector2(PanelRect.Size.X / 2, y) * s, text, size, color, HorizontalAlignment.Center);
    }

    private void Fill() => _list.Rows = _levels.Select(n => (SlotText.LevelTitle(n), (string?)Strings.Format("training.detail", n), true)).ToList();
}
