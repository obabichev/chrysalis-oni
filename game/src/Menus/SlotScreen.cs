using System;
using System.Globalization;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>What the slot list is for: choosing the slot of a new game, the slot to load from, or the slot whose levels Chapter Select lists.</summary>
public enum SlotPurpose { NewGame, Load, Chapter }

/// <summary>
/// The three save slots (milestone 6, spec §3.3): each row names the slot, where its game stands (our level title and
/// the save point), its difficulty, play time and when it was written; an empty slot says so, a damaged one shows
/// "Damaged". For a new game every slot can be chosen — a used one asks to be overwritten, a damaged one to be replaced
/// (its file is set aside) — before <see cref="Chosen"/>; for Load and Chapter Select only the slots Load can use (those with a game; with
/// Unlock all levels also the empty ones, demo D3). Each used or damaged slot has
/// a Delete button that asks first (<see cref="DeleteConfirmed"/>). Back returns.
/// </summary>
public sealed partial class SlotScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(110, 70, 1060, 580);
    private const float ListX = 150, ListY = 160, ListWidth = 770, RowHeight = 96;

    private readonly SaveSlots _slots;
    private readonly SlotPurpose _purpose;
    private readonly MenuList _list;
    private readonly Func<SaveSlot, bool> _loadable;

    /// <param name="loadable">For Load: the slots that can be chosen (default: those with a game).</param>
    public SlotScreen(SaveSlots slots, SlotPurpose purpose, Func<SaveSlot, bool>? loadable = null)
    {
        _slots = slots;
        _purpose = purpose;
        _loadable = loadable ?? (slot => slot.State == SlotState.Ready);
        _list = Add(new MenuList("slot", 0, SaveSlots.Count), new Rect2(ListX, ListY, ListWidth, SaveSlots.Count * RowHeight));
        _list.Chosen += index => Choose(index + 1);
        for (int i = 0; i < SaveSlots.Count; i++)
        {
            int number = i + 1;
            Add(new MenuButton("delete" + number, "slot.delete", i, 1), new Rect2(ListX + ListWidth + 30, ListY + i * RowHeight + 23, 180, 50))
                .Pressed += () => AskDelete(number);
        }
        Add(new MenuButton("back", "menu.back", SaveSlots.Count), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
        Fill();
    }

    /// <summary>A slot was chosen (for a new game: after the overwrite or replace question was answered yes).</summary>
    public event Action<int>? Chosen;

    /// <summary>The player confirmed deleting a slot.</summary>
    public event Action<int>? DeleteConfirmed;

    public override MenuPage BuildPage() => Page("slots");

    /// <summary>The rows again from the slots (after a delete).</summary>
    public void Update()
    {
        Fill();
        ItemsChanged();
    }

    /// <summary>Asks whether to delete slot <paramref name="number"/> (also <c>--menu=confirm-delete</c>).</summary>
    public void AskDelete(int number) =>
        Canvas?.Push(Confirm.Ask("slot.delete_title", "slot.delete_body", () => DeleteConfirmed?.Invoke(number), null,
            number, SlotText.Where(_slots[number])));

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
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s,
            Strings.Get(_purpose switch { SlotPurpose.NewGame => "slot.title_new", SlotPurpose.Chapter => "slot.title_chapter", _ => "slot.title_load" }), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
    }

    private void Fill()
    {
        var rows = new (string, string?, bool)[SaveSlots.Count];
        foreach (var slot in _slots.All)
        {
            var (text, detail) = SlotText.Row(slot);
            rows[slot.Number - 1] = (text, detail, _purpose == SlotPurpose.NewGame || _loadable(slot));
            WidgetOf("delete" + slot.Number)?.SetEnabled("delete" + slot.Number, slot.State != SlotState.Empty);
        }
        _list.Rows = rows;
    }

    private void Choose(int number)
    {
        var slot = _slots[number];
        if (_purpose != SlotPurpose.NewGame || slot.State == SlotState.Empty) Chosen?.Invoke(number);
        else if (slot.State == SlotState.Ready)
            Canvas?.Push(Confirm.Ask("slot.overwrite_title", "slot.overwrite_body", () => Chosen?.Invoke(number), null, number, SlotText.Where(slot)));
        else Canvas?.Push(Confirm.Ask("slot.damaged_title", "slot.damaged_body", () => Chosen?.Invoke(number), null, number));
    }
}

/// <summary>Our words for a slot and its places (the ruling "Level and movie titles are ours"): never the data's level names.</summary>
public static class SlotText
{
    /// <summary>Our title of level <paramref name="level"/> (<c>level.N.title</c>), or "Level N" for a number we have no title for.</summary>
    public static string LevelTitle(int level) =>
        Strings.Table.Has($"level.{level}.title") ? Strings.Get($"level.{level}.title") : Strings.Format("level.unknown", level);

    /// <summary>"Level start" for save point 0, else "Save point K".</summary>
    public static string PointName(int savePoint) => savePoint == 0 ? Strings.Get("load.start") : Strings.Format("load.point", savePoint);

    public static string DifficultyName(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => Strings.Get("difficulty.easy"),
        Difficulty.Hard => Strings.Get("difficulty.hard"),
        _ => Strings.Get("difficulty.normal"),
    };

    /// <summary>Hours and minutes of play.</summary>
    public static string PlayTime(double seconds)
    {
        int minutes = (int)(seconds / 60);
        return Strings.Format("slot.play_time", minutes / 60, minutes % 60);
    }

    /// <summary>Where the slot's game stands: "Warehouse, Save point 2" (a slot with nothing reached yet stands at level 1's start).</summary>
    public static string Where(SaveSlot slot) => slot.Last is { } last
        ? Strings.Format("slot.where", LevelTitle(last.Level), PointName(last.SavePoint))
        : Strings.Format("slot.where", LevelTitle(1), PointName(0));

    /// <summary>A slot row: "Slot N: where" and "difficulty · play time · written", or "Empty" / "Damaged".</summary>
    public static (string Text, string? Detail) Row(SaveSlot slot) => slot.State switch
    {
        SlotState.Ready => (Strings.Format("slot.row", slot.Number, Where(slot)),
            Strings.Format("slot.detail", DifficultyName(slot.Difficulty), PlayTime(slot.PlaySeconds),
                slot.Written.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))),
        SlotState.Damaged => (Strings.Format("slot.row", slot.Number, Strings.Get("slot.damaged")), Strings.Get("slot.damaged_detail")),
        _ => (Strings.Format("slot.row", slot.Number, Strings.Get("slot.empty")), null),
    };

    /// <summary>The main menu's line under Continue: "Slot N: where · difficulty · play time".</summary>
    public static string Summary(SaveSlot slot) =>
        Strings.Format("menu.main.continue_summary", slot.Number, Where(slot), DifficultyName(slot.Difficulty), PlayTime(slot.PlaySeconds));
}
