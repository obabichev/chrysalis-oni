using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// Draws <see cref="SkipNotice"/> on the skip's black: "Skipping…" and a turning arc at the bottom right, in the HUD's
/// font and colours. <see cref="Running"/> is how long the unseen ticks have run (null: the note is off).
/// </summary>
public partial class SkipNoteView : Control
{
    private double? _running;

    public double? Running
    {
        get => _running;
        set
        {
            _running = value;
            Visible = value is { } running && SkipNotice.Alpha(running) > 0;
            if (Visible) QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_running is not { } running) return;
        float alpha = SkipNotice.Alpha(running);
        var size = Size;
        var font = UiSkin.Hud.Get(16, true, HudLayer.TextScaleOf(size.Y));
        string label = Strings.Get(SkipNotice.MessageKey);
        float margin = size.Y * 0.04f, ring = font.Size * 1.1f, gap = font.Size * 0.5f, line = Mathf.Max(1.5f, ring * 0.12f);
        float width = ring + gap + font.Width(label), height = Mathf.Max(ring, font.Height);
        var corner = new Vector2(size.X - margin - width, size.Y - margin - height);
        var centre = new Vector2(corner.X + ring / 2, corner.Y + height / 2);
        float radius = ring / 2 * 0.82f;
        DrawArc(centre, radius, 0, Mathf.Tau, 48, new Color(1, 1, 1, 0.22f * alpha), line, true);
        float start = -Mathf.Pi / 2 + SkipNotice.Spin(running) * Mathf.Tau;
        DrawArc(centre, radius, start, start + Mathf.Tau / 3, 24, UiSkin.Text with { A = alpha }, line, true);
        var at = new Vector2(corner.X + ring + gap, corner.Y + (height - font.Height) / 2 + font.Ascent);
        DrawString(font.Font, at, label, HorizontalAlignment.Left, -1, font.Size, new Color(1, 1, 1, 0.85f * alpha));
    }
}
