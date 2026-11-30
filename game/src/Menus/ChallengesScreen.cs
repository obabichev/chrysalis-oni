using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Challenges (challenge spec §4): the bonus levels (<see cref="ChallengeCatalog"/>) by our own titles. Choosing one raises
/// <see cref="Chosen"/>; Main then asks its difficulty and plays it with no slot. Quitting it from the pause menu returns
/// here. Back returns to the main menu. Modelled on <see cref="TrainingScreen"/>.
/// </summary>
public sealed partial class ChallengesScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 90, 1000, 540);
    private const int VisibleRows = 4;

    private readonly IReadOnlyList<ChallengeEntry> _entries;
    private readonly MenuList _list;
    private readonly string? _focus;

    /// <param name="focus">The challenge to focus (the one just left), or null for the first.</param>
    public ChallengesScreen(IReadOnlyList<ChallengeEntry> entries, string? focus = null)
    {
        _entries = entries;
        _list = Add(new MenuList("entry", 0, VisibleRows),
            new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 110, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += index => Chosen?.Invoke(_entries[index].Id);
        Fill();
        int at = entries.ToList().FindIndex(e => e.Id == focus);
        _focus = at >= 0 ? _list.IdOf(at) : null;
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The challenge's id (its level file's name).</summary>
    public event Action<string>? Chosen;

    public override string? InitialFocus => _focus;

    public override MenuPage BuildPage() => Page("challenges");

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
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Get("challenges.title"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        string note = Strings.Get("challenges.note");
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 72) * s, note,
            UiSkin.FitSize(note, UiSkin.FontSize(16, s), (PanelRect.Size.X - 80) * s), UiSkin.Accent, HorizontalAlignment.Center);
    }

    private void Fill() => _list.Rows = _entries.Select(e => (Strings.Get(e.TitleKey), (string?)Strings.Get(e.DetailKey), true)).ToList();
}
