using System;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>
/// A challenge's results (challenge spec §4), over the frozen world: victory or defeat, waves cleared, time and enemies
/// defeated; Again starts it afresh at the same difficulty and Menu returns to the Challenges list. Back does nothing (a choice is needed).
/// </summary>
public sealed partial class ChallengeResultsScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(340, 150, 600, 420);
    private readonly ChallengeSummary _summary;

    public ChallengeResultsScreen(ChallengeSummary summary)
    {
        _summary = summary;
        Add(new MenuButton("again", "challenge.again", 0, 0), new Rect2(PanelRect.Position.X + 40, PanelRect.End.Y - 80, 250, 46)).Pressed += () => Again?.Invoke();
        Add(new MenuButton("menu", "challenge.menu", 0, 1), new Rect2(PanelRect.End.X - 290, PanelRect.End.Y - 80, 250, 46)).Pressed += () => ToMenu?.Invoke();
    }

    public event Action? Again, ToMenu;

    public override bool ShowsBackground => false;

    public override MenuPage BuildPage() => Page("challenge_results", backCloses: false);

    public override void _Draw()
    {
        float s = UiScale;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.66f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        var centre = panel.Position + new Vector2(PanelRect.Size.X / 2, 0) * s;
        UiSkin.DrawText(this, centre + new Vector2(0, 30) * s, Strings.Get(ChallengeCatalog.ResultKey(_summary.End)), UiSkin.FontSize(36, s),
            _summary.End == ChallengeEnd.Victory ? UiSkin.Text : UiSkin.Danger, HorizontalAlignment.Center, bold: true);
        UiSkin.DrawText(this, centre + new Vector2(0, 120) * s, Strings.Format("challenge.results_waves", _summary.WavesCleared, _summary.Waves),
            UiSkin.FontSize(22, s), UiSkin.Accent, HorizontalAlignment.Center);
        UiSkin.DrawText(this, centre + new Vector2(0, 165) * s, Strings.Format("challenge.results_time", ChallengeCatalog.Time(_summary.Ticks)),
            UiSkin.FontSize(22, s), UiSkin.Accent, HorizontalAlignment.Center);
        UiSkin.DrawText(this, centre + new Vector2(0, 210) * s, Strings.Format("challenge.results_kills", _summary.Kills),
            UiSkin.FontSize(22, s), UiSkin.Accent, HorizontalAlignment.Center);
    }
}
