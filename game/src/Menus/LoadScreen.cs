using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Load (milestone 6, spec Done-when 2; the ruling "Continue and Load"): the levels reached in one slot, in the game's
/// order, each with the number of its save points; choosing one opens the same screen for that level's save points
/// ("Level start", "Save point K"), and choosing one of those raises <see cref="LoadChosen"/>. The entries come from
/// <see cref="SaveSlot.LoadList"/>: a level the data set lacks is listed greyed out ("Not in this data set") and can not
/// be chosen (Review Focus 4). Back returns one step.
/// </summary>
public sealed partial class LoadScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 50, 1000, 620);
    private const int VisibleRows = 7;

    private readonly SaveSlot _slot;
    private readonly IReadOnlyList<LoadEntry> _entries;
    private readonly Difficulty _difficulty;
    private readonly int? _level;
    private readonly List<(int Level, int Point)> _rows = new();
    private readonly MenuList _list;

    /// <param name="difficulty">The game's: the slot's, or the one just chosen for a new game in an empty slot.</param>
    /// <param name="level">Null: the slot's levels; a level: its save points.</param>
    public LoadScreen(SaveSlot slot, IReadOnlyList<LoadEntry> entries, Difficulty difficulty, int? level = null)
    {
        _slot = slot;
        _difficulty = difficulty;
        _entries = entries;
        _level = level;
        _list = Add(new MenuList("entry", 0, VisibleRows), new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 100, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += Choose;
        Fill();
        // Below every row of the list (a slot can hold up to 14 levels or 10 save points of one).
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The slot, the level and the save point to start.</summary>
    public event Action<int, int, int>? LoadChosen;

    public override MenuPage BuildPage() => Page("load");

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
        string title = _level is { } level ? Strings.Format("load.title_points", _slot.Number, SlotText.LevelTitle(level)) : Strings.Format("load.title", _slot.Number);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, title, UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 68) * s, SlotText.DifficultyName(_difficulty),
            UiSkin.FontSize(17, s), UiSkin.Accent, HorizontalAlignment.Center);
    }

    private void Fill()
    {
        _rows.Clear();
        _list.Rows = _level is { } level ? PointRows(level) : LevelRows();
    }

    private IReadOnlyList<(string, string?, bool)> LevelRows()
    {
        var rows = new List<(string, string?, bool)>();
        foreach (var group in _entries.GroupBy(e => e.Level))
        {
            var first = group.First();
            _rows.Add((group.Key, -1));
            string detail = first.Available
                ? Strings.Format("load.level_detail", group.Key, group.Count())
                : Strings.Get(first.UnavailableKey ?? "load.missing_level");
            rows.Add((SlotText.LevelTitle(group.Key), detail, first.Available));
        }
        return rows;
    }

    private IReadOnlyList<(string, string?, bool)> PointRows(int level)
    {
        var rows = new List<(string, string?, bool)>();
        foreach (var entry in _entries.Where(e => e.Level == level))
        {
            _rows.Add((level, entry.SavePoint));
            rows.Add((SlotText.PointName(entry.SavePoint), SlotText.LevelTitle(level), entry.Available));
        }
        return rows;
    }

    private void Choose(int index)
    {
        var (level, point) = _rows[index];
        if (point >= 0)
        {
            LoadChosen?.Invoke(_slot.Number, level, point);
            return;
        }
        var points = new LoadScreen(_slot, _entries, _difficulty, level);
        points.LoadChosen += (slot, l, p) => LoadChosen?.Invoke(slot, l, p);
        Canvas?.Push(points);
    }
}
