using Godot;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The loading screen: the window filled dark, a panel with the line given to <see cref="Begin"/> (our own text, e.g.
/// <c>loading.level</c>) and a progress bar, drawn from our own skin (milestone 6) and centred in the 1280 × 720 safe
/// area. <see cref="Report"/> is safe to call from the loading thread.
/// </summary>
public partial class LoadingScreen : Control
{
    private const float PanelWidth = 640, PanelHeight = 128;

    private string _text = "";
    private volatile float _progress;
    private float _shown = -1;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
        Hide();
    }

    public void Begin(string text)
    {
        _text = text;
        _progress = 0;
        _shown = -1;
        Show();
        QueueRedraw();
    }

    /// <summary>Safe to call from the loading thread.</summary>
    public void Report(float progress) => _progress = progress;

    public void End() => Hide();

    public override void _Process(double delta)
    {
        if (!Visible || _progress == _shown) return;
        _shown = _progress;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float scale = UiSkin.ScaleFor(Size);
        var top = UiSkin.Background;
        var bottom = new Color(0.03f, 0.07f, 0.15f);
        DrawPolygon(new[] { Vector2.Zero, new Vector2(Size.X, 0), Size, new Vector2(0, Size.Y) }, new[] { top, top, bottom, bottom });
        var size = new Vector2(PanelWidth, PanelHeight) * scale;
        var panel = new Rect2(new Vector2((Size.X - size.X) / 2, Size.Y * 0.62f - size.Y / 2), size);
        UiSkin.DrawPanel(this, panel, scale);
        UiSkin.DrawText(this, panel.Position + new Vector2(40, 26) * scale, _text, UiSkin.FontSize(24, scale), UiSkin.Text, bold: true);
        var bar = new Rect2(panel.Position + new Vector2(40, 74) * scale, new Vector2(PanelWidth - 80, 18) * scale);
        UiSkin.DrawBar(this, bar, Mathf.Max(0, _shown), scale);
    }
}
