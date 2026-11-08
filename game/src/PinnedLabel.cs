using Godot;

namespace OniNextgen.Game;

/// <summary>
/// A debug label pinned to a point in the world but drawn on a canvas layer (review M6 of the fog branch): a Label3D is
/// fogged and cut by the far plane, these never are. Centred on the point, above it (<see cref="Above"/>) or below;
/// hidden while the point is behind the camera. <see cref="Place"/> every frame.
/// </summary>
public sealed partial class PinnedLabel : Label
{
    /// <summary>The text sits above the point (its bottom edge on it); otherwise below (its top edge on it).</summary>
    public bool Above { get; init; }

    public PinnedLabel(int fontSize, Color colour)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        HorizontalAlignment = HorizontalAlignment.Center;
        AddThemeFontOverride("font", UiFonts.Default);
        AddThemeFontSizeOverride("font_size", fontSize);
        AddThemeConstantOverride("outline_size", 6);
        AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
        Modulate = colour;
    }

    /// <summary>Moves the label to where <paramref name="point"/> (engine space) shows through the current 3D camera.</summary>
    public void Place(Vector3 point)
    {
        var camera = GetViewport()?.GetCamera3D();
        if (camera is null || camera.IsPositionBehind(point))
        {
            Visible = false;
            return;
        }
        Visible = true;
        var at = camera.UnprojectPosition(point);
        var size = GetCombinedMinimumSize();
        Size = size;
        Position = new Vector2(at.X - size.X / 2, Above ? at.Y - size.Y : at.Y);
    }
}
