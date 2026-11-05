using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Chapter Select (spec §6): one row per level the slot has reached (<see cref="SaveSlot.ChapterList"/>), in the game's order; each starts from
/// that level's first autosave, kept for it, else from the level's start. A level the data set lacks is greyed out and can not be chosen. Back returns.
/// </summary>
public sealed partial class ChapterSelectScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 50, 1000, 620);
    private const int VisibleRows = 7;

    private readonly SaveSlot _slot;
    private readonly IReadOnlyList<ChapterEntry> _entries;
    private readonly Difficulty _difficulty;
    private readonly MenuList _list;

    /// <param name="difficulty">The game's: the slot's, or the one just chosen for a new game in an empty slot.</param>
    public ChapterSelectScreen(SaveSlot slot, IReadOnlyList<ChapterEntry> entries, Difficulty difficulty)
    {
        _slot = slot;
        _entries = entries;
        _difficulty = difficulty;
        _list = Add(new MenuList("entry", 0, VisibleRows), new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 100, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += index => LevelChosen?.Invoke(_slot.Number, _entries[index].Level);
        Fill();
        // Below every row of the list (a slot can hold up to 14 levels).
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The slot and the level to start.</summary>
    public event Action<int, int>? LevelChosen;

    public override MenuPage BuildPage() => Page("chapter");

    public override void Refresh()
    {
        Fill();
        base.Refresh();
    }

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Format("chapter.title", _slot.Number), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 68) * s, SlotText.DifficultyName(_difficulty),
            UiSkin.FontSize(17, s), UiSkin.Accent, HorizontalAlignment.Center);
    }

    private void Fill() => _list.Rows = _entries.Select(e => (SlotText.LevelTitle(e.Level),
        (string?)(e.Available ? Strings.Format("level.unknown", e.Level) : Strings.Get(e.UnavailableKey ?? "load.missing_level")), e.Available)).ToList();
}
