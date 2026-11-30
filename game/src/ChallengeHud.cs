using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// A challenge's own HUD lines (challenge spec §2), in our own words (strings.tsv): the banner ("Wave 3 of 10", "Wave
/// cleared", "All waves cleared") a little above the middle, and the enemies left at the top right while a wave runs.
/// </summary>
public sealed partial class ChallengeHud : Control
{
    public ChallengeDirector? Director { get; set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        Visible = Director is not null;
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        if (Director is not { } d) return;
        float s = UiSkin.ScaleFor(Size);
        if (d.Banner is { } banner)
        {
            string text = banner.Kind switch
            {
                ChallengeBannerKind.Wave => Strings.Format("challenge.wave", banner.Wave, banner.Waves),
                ChallengeBannerKind.Cleared => Strings.Get("challenge.cleared"),
                _ => Strings.Get("challenge.victory"),
            };
            UiSkin.DrawText(this, new Vector2(Size.X / 2, Size.Y * 0.28f), text, UiSkin.FontSize(40, s), UiSkin.Text, HorizontalAlignment.Center, bold: true);
        }
        if (d.Phase == ChallengePhase.Fighting)
            UiSkin.DrawText(this, new Vector2(Size.X - 32 * s, 28 * s), Strings.Format("challenge.enemies", d.Alive), UiSkin.FontSize(20, s), UiSkin.Accent,
                HorizontalAlignment.Right);
    }
}
