using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Menus;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;

namespace OniNextgen.Game;

/// <summary>
/// What the HUD marks in the 3-D view: the objective marker (R-Marker, Genshin-style: an icon over the
/// <c>target_set</c> flag with its distance in metres; off screen it rides an inset ellipse with an arrow toward the
/// target; it fades out near the target and pulses when the target changes) and the awareness marks (5b-1, the user's decision: "?"
/// over an enemy AI that is suspicious, "!" for 2 s when one turns alerted, nothing while it is unaware; enemies only, not
/// over the dead, faded out during any cutscene, hidden off screen or behind a wall; <see cref="AwarenessMarks{TKey}"/>).
/// The caller hides all of them during cutscenes and modal screens.
/// </summary>
public sealed class HudMarks
{
    public static readonly Color MarkerColour = new(1f, 0.85f, 0.25f), MarkerEdge = new(0.1f, 0.07f, 0f, 0.85f);

    /// <summary>How far above the head bone the awareness mark's anchor floats (metres), and its gap above that as a fraction of the window height.</summary>
    public const float MarkAbove = 0.25f, MarkGap = 0.008f;

    /// <summary>The awareness glyph's original point size (scaled like the marker's distance by the height / 480 × 0.75).</summary>
    public const int AwarenessSize = 16;

    private readonly AwarenessMarks<Fighter> _awareness = new();
    private readonly PhysicsRayQueryParameters3D _occlusion = new();   // reused: see GodotCollisionWorld
    private readonly Vector2[] _diamond = new Vector2[4], _inner = new Vector2[4], _arrow = new Vector2[3], _arrowEdge = new Vector2[4];

    /// <summary>The head position of a fighter's view (engine space), null without a view.</summary>
    public Func<Fighter, Vector3?> HeadOf { get; set; } = _ => null;

    public void Reset() => _awareness.Clear();

    /// <summary>Feeds the awareness marks every frame (also in cutscenes, where they fade out, and while they are not drawn).</summary>
    public void UpdateAwareness(LevelWorld world)
    {
        var fighters = world.Combat.Fighters;
        foreach (var fighter in fighters)
        {
            var (awareness, shown) = Awareness.Of(world, fighter);
            _awareness.Observe(world.Tick, fighter, awareness, shown);
        }
        _awareness.Retain(fighters);
    }

    /// <summary>Draws the awareness marks: the glyph above the head, the outgoing one fading under it.</summary>
    public void DrawAwareness(CanvasItem c, HudFrame f)
    {
        if (f.Camera is not { } camera || f.Player is not { } player) return;
        var space = f.Space ?? camera.GetWorld3D()?.DirectSpaceState;
        var font = UiSkin.Hud.Get(AwarenessSize, true, f.Size.Y / 480 * 0.75f);
        float s = f.Size.Y / 1080f, lift = Mathf.Max(3, MarkGap * f.Size.Y) + 8 * s;
        foreach (var fighter in f.World.Combat.Fighters)
        {
            if (fighter == player) continue;
            var mark = _awareness.Mark(fighter, f.World.Tick);
            var outgoing = _awareness.Outgoing(fighter, f.World.Tick);
            if (mark is null && outgoing is null || HeadOf(fighter) is not { } head) continue;
            var point = head + new Vector3(0, MarkAbove, 0);
            if (!OnScreen(camera, f, point, out var screen) || Occluded(space, camera, point)) continue;
            if (outgoing is { } o) DrawGlyph(c, font, screen - new Vector2(0, lift), o, s);
            if (mark is { } m) DrawGlyph(c, font, screen - new Vector2(0, lift), m, s);
        }
    }

    private static void DrawGlyph(CanvasItem c, UiFont font, Vector2 bottom, AwarenessMark mark, float s)
    {
        string text = mark.Glyph == AwarenessGlyph.Question ? "?" : "!";
        var at = new Vector2(bottom.X - font.Width(text) / 2, bottom.Y);
        c.DrawString(font.Font, at + new Vector2(1.5f, 1.5f) * s, text, HorizontalAlignment.Left, -1, font.Size, new Color(0, 0, 0, 0.8f * mark.Alpha));
        c.DrawString(font.Font, at, text, HorizontalAlignment.Left, -1, font.Size, MarkerColour with { A = mark.Alpha });
    }

    /// <summary>The point's place on screen, false when it is behind the camera or off screen.</summary>
    private static bool OnScreen(Camera3D camera, HudFrame f, Vector3 point, out Vector2 screen)
    {
        screen = default;
        if (camera.IsPositionBehind(point)) return false;
        screen = camera.UnprojectPosition(point);
        return screen.X >= 0 && screen.Y >= 0 && screen.X <= f.Size.X && screen.Y <= f.Size.Y;
    }

    /// <summary>A wall (any collision body) lies between the camera and the point.</summary>
    private bool Occluded(PhysicsDirectSpaceState3D? space, Camera3D camera, Vector3 point)
    {
        if (space is null) return false;
        var from = camera.GlobalPosition;
        var toward = point - from;
        float length = toward.Length();
        if (length <= 0.5f) return false;
        _occlusion.From = from;
        _occlusion.To = from + toward * ((length - 0.4f) / length);
        var hit = space.IntersectRay(_occlusion);
        using var release = GodotPin.Scope(hit);
        return hit.Count > 0;
    }

    /// <summary>Draws the objective marker; <paramref name="pulseSeconds"/> is the time since the target or objective changed.</summary>
    public void DrawMarker(CanvasItem c, HudFrame f, double pulseSeconds, float avoidBottom)
    {
        if (f.Camera is not { } camera || f.Player is not { } player || f.World.Text.Target is not { } target) return;
        var flag = OniSpace.ToEngine(target + new System.Numerics.Vector3(0, MarkerModel.Height, 0));
        var point = new Vector3(flag.X, flag.Y, flag.Z);
        bool behind = camera.IsPositionBehind(point);
        var projected = camera.UnprojectPosition(point);
        float distance = System.Numerics.Vector3.Distance(target, player.Position);
        var place = MarkerModel.Place(new System.Numerics.Vector2(f.Size.X, f.Size.Y), new System.Numerics.Vector2(projected.X, projected.Y),
            behind, distance, f.World.Text.TargetMinDistance);
        if (place.Alpha <= 0) return;
        var at = new Vector2(place.Position.X, place.Position.Y);
        float s = f.Size.Y / 1080f;
        // Keep clear of the dials and the ammo number at the bottom.
        if (!place.OnScreen && at.Y > avoidBottom - 40 * s) at.Y = avoidBottom - 40 * s;
        float scale = MarkerModel.PulseAt((float)pulseSeconds) * s;
        float alpha = place.Alpha;

        // The icon: a diamond with a dot, outlined.
        float r = 20 * scale;
        var diamond = _diamond;
        diamond[0] = at + new Vector2(0, -r);
        diamond[1] = at + new Vector2(r * 0.8f, 0);
        diamond[2] = at + new Vector2(0, r);
        diamond[3] = at + new Vector2(-r * 0.8f, 0);
        c.DrawColoredPolygon(diamond, MarkerEdge with { A = MarkerEdge.A * alpha });
        for (int i = 0; i < 4; i++) _inner[i] = at + (diamond[i] - at) * 0.72f;
        c.DrawColoredPolygon(_inner, MarkerColour with { A = alpha });
        c.DrawCircle(at, 3.2f * scale, MarkerEdge with { A = MarkerEdge.A * alpha });

        if (!place.OnScreen)
        {
            // The arrow outside the icon, pointing toward the target.
            var d = Vector2.FromAngle(place.ArrowAngle);
            var side = new Vector2(-d.Y, d.X);
            var tip = at + d * (r + 14 * s);
            var arrow = _arrow;
            arrow[0] = tip;
            arrow[1] = tip - d * 11 * s + side * 8 * s;
            arrow[2] = tip - d * 11 * s - side * 8 * s;
            c.DrawColoredPolygon(arrow, MarkerColour with { A = alpha });
            _arrowEdge[0] = _arrowEdge[3] = arrow[0];
            _arrowEdge[1] = arrow[1];
            _arrowEdge[2] = arrow[2];
            c.DrawPolyline(_arrowEdge, MarkerEdge with { A = MarkerEdge.A * alpha }, 1.5f * s, true);
        }

        // The distance below the icon.
        var font = UiSkin.Hud.Get(9, true, f.Size.Y / 480 * 0.75f);
        float w = font.Width(place.Distance);
        var textAt = new Vector2(at.X - w / 2, at.Y + r + 6 * s + font.Ascent);
        c.DrawString(font.Font, textAt + new Vector2(1.5f, 1.5f) * s, place.Distance, HorizontalAlignment.Left, -1, font.Size, new Color(0, 0, 0, 0.8f * alpha));
        c.DrawString(font.Font, textAt, place.Distance, HorizontalAlignment.Left, -1, font.Size, new Color(1, 1, 1, alpha));
    }
}
