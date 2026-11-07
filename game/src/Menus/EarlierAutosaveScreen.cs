using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>
/// "Earlier autosave" (spec §6), from the pause menu: the rolling autosaves but the newest, by level and how long ago (in play time), so a bad moment can not trap her. Each file is
/// tried as the screen opens (<see cref="SnapshotFiles.Examine"/>): one that does not read shows as damaged and can not be chosen, and stays on disk. One of
/// another format version can be chosen, and is spec §6.1's. Back returns to the pause menu.
/// </summary>
public sealed partial class EarlierAutosaveScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(240, 150, 800, 420);

    private readonly IReadOnlyList<SnapshotEntry> _entries;
    private readonly Func<SnapshotEntry, string> _age;

    /// <param name="age">How long ago an entry was taken ("2 min ago"; <see cref="SaveAge"/>); default: its date and time.</param>
    public EarlierAutosaveScreen(IReadOnlyList<SnapshotEntry> entries, Func<SnapshotEntry, string>? age = null)
    {
        _entries = entries;
        _age = age ?? When;
        var list = Add(new MenuList("entry", 0, Math.Max(1, entries.Count)), new Rect2(PanelRect.Position.X + 50, PanelRect.Position.Y + 90, PanelRect.Size.X - 100, entries.Count * 58));
        list.Rows = entries.Select(Row).ToList();
        list.Chosen += index => Chosen?.Invoke(_entries[index]);
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    public event Action<SnapshotEntry>? Chosen;

    public override bool ShowsBackground => false;

    public override MenuPage BuildPage() => Page("earlier");

    public override void _Draw()
    {
        float s = UiScale;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.66f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Get("save.earlier_title"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
    }

    private (string, string?, bool) Row(SnapshotEntry entry)
    {
        var condition = SnapshotFiles.Examine(entry.Path);
        string title = entry.Level > 0 ? SlotText.LevelTitle(entry.Level) : Strings.Get("save.unknown_level");
        string detail = condition switch
        {
            SnapshotCondition.Damaged => Strings.Get("load.damaged"),
            SnapshotCondition.OlderVersion => Strings.Get("save.older_row"),
            _ => _age(entry),
        };
        return (title, detail, condition != SnapshotCondition.Damaged);
    }

    private static string When(SnapshotEntry entry)
    {
        var written = entry.Carry?.Written ?? new DateTimeOffset(File.GetLastWriteTimeUtc(entry.Path), TimeSpan.Zero);
        return written.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
