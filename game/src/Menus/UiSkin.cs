using System;
using System.Collections.Generic;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' own look (milestone 6, the rulings "No original art" and "Menu look and background"): our vector-drawn
/// cut-corner panels and buttons in the original's palette, and PT Sans (SIL OFL 1.1, <c>res://fonts</c>). Colours are
/// measured from the original's text console as drawn by the HUD (docs/formats/hud.md §3.2–3.3): the frame is a tube
/// of a light edge #6699EE around a dark core #14478C, the button fill #114488, the text orange #FF7F00 and the
/// heading blue #74D0FF; the shapes are ours. Everything is drawn in window pixels at a <c>scale</c> (window pixels per
/// virtual pixel of the 1280 × 720 safe area), with fonts rasterised at the scaled size, so it is crisp at any window.
/// </summary>
public static class UiSkin
{
    public static readonly Color Frame = new("6699ee");
    public static readonly Color FrameLight = new("c4dcff");
    public static readonly Color FrameDark = new("14478c");
    public static readonly Color Panel = new(0.008f, 0.016f, 0.035f, 0.94f);
    public static readonly Color Button = new("0f3c7a");
    public static readonly Color ButtonFocused = new("1d5cb0");
    public static readonly Color ButtonPressed = new("0a2a58");
    public static readonly Color ButtonDisabled = new(0.04f, 0.09f, 0.17f, 0.85f);
    public static readonly Color Text = new("ff7f00");
    public static readonly Color TextFocused = new("ffc040");
    public static readonly Color TextDisabled = new("7a6550");
    public static readonly Color Accent = new("74d0ff");
    public static readonly Color Danger = new("ff4a30");
    public static readonly Color Background = new("02050c");

    /// <summary>The corner cut and the frame tube's width (virtual pixels).</summary>
    public const float Cut = 16, Bevel = 2;

    /// <summary>The safe area the menus are laid out in (virtual pixels).</summary>
    public const float VirtualWidth = 1280, VirtualHeight = 720;

    public const string RegularPath = "res://fonts/PTSans-Regular.ttf", BoldPath = "res://fonts/PTSans-Bold.ttf";

    private static Font? _regular, _bold;

    /// <summary>PT Sans Regular (the system UI font when the file cannot be read, with a warning).</summary>
    public static Font Regular => _regular ??= LoadFont(RegularPath, bold: false);

    /// <summary>PT Sans Bold.</summary>
    public static Font Bold => _bold ??= LoadFont(BoldPath, bold: true);

    /// <summary>
    /// The HUD's fonts (the ruling "The HUD's skin seam"): the one place the HUD, its dials and marks, the text consoles
    /// and their paragraph layout get a font from. The default, <see cref="OriginalHudFonts"/>, keeps today's
    /// original-style Tahoma (<see cref="UiFonts"/>); the asset milestone swaps it for our own.
    /// </summary>
    public static IHudFonts Hud { get; set; } = new OriginalHudFonts();

    /// <summary>Window pixels per virtual pixel: the 1280 × 720 safe area fitted into the window, at least 0.5.</summary>
    public static float ScaleFor(Vector2 window) => Math.Max(0.5f, Math.Min(window.X / VirtualWidth, window.Y / VirtualHeight));

    /// <summary>
    /// A panel: the cut-corner shape (top-left and bottom-right cut) filled dark, framed by the blue tube, with a short
    /// tab on the top edge; <paramref name="focused"/> lights the frame.
    /// </summary>
    public static void DrawPanel(CanvasItem c, Rect2 rect, float scale, bool focused = false)
    {
        float cut = Cut * scale;
        c.DrawColoredPolygon(CutRect(rect, cut, cut), Panel);
        DrawTube(c, rect, cut, 0, scale, focused ? FrameLight : Frame);
        // The tab: a slanted bar riding on the top edge after the cut (our own detail in the original's spirit).
        float a = rect.Position.X + cut + 10 * scale, b = a + 64 * scale, top = rect.Position.Y, h = 4 * scale;
        c.DrawColoredPolygon(new[] { new Vector2(a, top), new Vector2(a + h, top - h), new Vector2(b + h, top - h), new Vector2(b, top) },
            focused ? FrameLight : Frame);
    }

    /// <summary>What a portrait's frame adds around the picture, in window pixels at <paramref name="scale"/>: room for the tube, never less than it needs at a small scale.</summary>
    public static float InsertFrameMargin(float scale) => Math.Max(5, 5 * scale);

    /// <summary>
    /// R-InsertFrame (hud.md; the user's decision, not the original's look): the backing behind a talking portrait: the
    /// panel's dark fill in the frame's cut-corner shape, so a picture with transparency reads on any scene. Draw
    /// <see cref="DrawInsertFrame"/> after the picture.
    /// </summary>
    public static void DrawInsertBacking(CanvasItem c, Rect2 picture, float scale)
    {
        float margin = InsertFrameMargin(scale);
        c.DrawColoredPolygon(CutRect(picture.Grow(margin), margin * 2, margin * 2), Panel with { A = 1 });
    }

    /// <summary>
    /// R-InsertFrame: the thin frame around a talking portrait: the panels' blue tube and tab at a small size, the cuts as
    /// deep as the margin is wide twice, so the picture's corners just meet them.
    /// </summary>
    public static void DrawInsertFrame(CanvasItem c, Rect2 picture, float scale)
    {
        float margin = InsertFrameMargin(scale);
        var outer = picture.Grow(margin);
        float cut = margin * 2;
        DrawTube(c, outer, cut, 0, 0.5f * scale, Frame);
        float a = outer.Position.X + cut + 4 * scale, b = a + 32 * scale, top = outer.Position.Y, h = Math.Max(2, 3 * scale);
        c.DrawColoredPolygon(new[] { new Vector2(a, top), new Vector2(a + h, top - h), new Vector2(b + h, top - h), new Vector2(b, top) }, Frame);
    }

    /// <summary>
    /// One line of text whose box starts at <paramref name="at"/> (the top; x is the left edge, the centre or the right
    /// edge by <paramref name="align"/>), <paramref name="size"/> window pixels high, snapped to whole pixels.
    /// </summary>
    public static void DrawText(CanvasItem c, Vector2 at, string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left,
        bool bold = false)
    {
        var font = bold ? Bold : Regular;
        float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        float x = align switch
        {
            HorizontalAlignment.Center => at.X - width / 2,
            HorizontalAlignment.Right => at.X - width,
            _ => at.X,
        };
        c.DrawString(font, new Vector2(MathF.Round(x), MathF.Round(at.Y + font.GetAscent(size))), text, HorizontalAlignment.Left, -1, size, color);
    }

    /// <summary>One line of text centred vertically in <paramref name="box"/> and placed horizontally by <paramref name="align"/> (with <paramref name="pad"/> at the sides).</summary>
    public static void DrawTextIn(CanvasItem c, Rect2 box, string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Center,
        bool bold = false, float pad = 0)
    {
        var font = bold ? Bold : Regular;
        float top = box.Position.Y + (box.Size.Y - font.GetHeight(size)) / 2;
        float x = align switch
        {
            HorizontalAlignment.Center => box.Position.X + box.Size.X / 2,
            HorizontalAlignment.Right => box.End.X - pad,
            _ => box.Position.X + pad,
        };
        DrawText(c, new Vector2(x, top), text, size, color, align, bold);
    }

    /// <summary>The width of <paramref name="text"/> at <paramref name="size"/> window pixels.</summary>
    public static float TextWidth(string text, int size, bool bold = false) =>
        (bold ? Bold : Regular).GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

    /// <summary>A font size in window pixels for <paramref name="virtualSize"/> virtual pixels (at least 8).</summary>
    public static int FontSize(float virtualSize, float scale) => Math.Max(8, (int)MathF.Round(virtualSize * scale));

    /// <summary><paramref name="size"/>, made smaller (down to 8) until <paramref name="text"/> fits <paramref name="width"/> window pixels (long Russian labels).</summary>
    public static int FitSize(string text, int size, float width, bool bold = false)
    {
        while (size > 8 && TextWidth(text, size, bold) > width) size--;
        return size;
    }

    public enum ButtonLook { Normal, Focused, Pressed, Disabled }

    /// <summary>
    /// A button: the cut-corner shape (top-right and bottom-left cut) filled blue and framed, its label in bold orange
    /// centred. Focused: a lighter fill and frame, the brighter label, an orange marker at the left and three slashes at
    /// the top-right cut. Disabled: dim fill, frame and label. A <paramref name="detail"/> stands at the right end in a smaller
    /// regular face, and the label is centred in what is left, made smaller if it would run into it.
    /// </summary>
    public static void DrawButton(CanvasItem c, Rect2 rect, string text, ButtonLook look, float scale, string? detail = null)
    {
        float cut = Cut * 0.75f * scale;
        var (fill, frame, label) = look switch
        {
            ButtonLook.Focused => (ButtonFocused, FrameLight, TextFocused),
            ButtonLook.Pressed => (ButtonPressed, Frame, Text),
            ButtonLook.Disabled => (ButtonDisabled, FrameDark, TextDisabled),
            _ => (Button, Frame, Text),
        };
        c.DrawColoredPolygon(CutRect(rect, 0, 0, cut, cut), fill);
        c.DrawPolyline(Closed(CutRect(rect.Grow(-0.5f * Math.Max(1, scale)), 0, 0, cut, cut)), frame, Math.Max(1, scale), true);
        if (look == ButtonLook.Focused)
        {
            DrawMarker(c, new Vector2(rect.Position.X - 8 * scale, rect.Position.Y + rect.Size.Y / 2), scale, Text);
            for (int i = 0; i < 3; i++)
            {
                float x = rect.End.X - cut - (22 - 6 * i) * scale, y = rect.Position.Y - 3 * scale;
                c.DrawLine(new Vector2(x, y), new Vector2(x + 4 * scale, y - 5 * scale), FrameLight, Math.Max(1, 1.5f * scale), true);
            }
        }
        if (detail is null)
        {
            DrawTextIn(c, rect, text, FontSize(20, scale), label, HorizontalAlignment.Center, bold: true);
            return;
        }
        int detailSize = FontSize(15, scale);
        float pad = 12 * scale, detailWidth = TextWidth(detail, detailSize);
        DrawTextIn(c, rect, detail, detailSize, look == ButtonLook.Disabled ? TextDisabled : Accent, HorizontalAlignment.Right, pad: pad + cut * 0.5f);
        var rest = new Rect2(rect.Position, new Vector2(rect.Size.X - detailWidth - 2 * pad - cut * 0.5f, rect.Size.Y));
        DrawTextIn(c, rest, text, FitSize(text, FontSize(20, scale), rest.Size.X - pad, bold: true), label, HorizontalAlignment.Center, bold: true);
    }

    /// <summary>The focus marker: an orange arrow head pointing right, its tip at <paramref name="tip"/>.</summary>
    public static void DrawMarker(CanvasItem c, Vector2 tip, float scale, Color color)
    {
        float w = 10 * scale, h = 8 * scale;
        var arrow = new[] { tip, new Vector2(tip.X - w, tip.Y - h), new Vector2(tip.X - w * 0.6f, tip.Y), new Vector2(tip.X - w, tip.Y + h) };
        c.DrawColoredPolygon(arrow, color);
        c.DrawPolyline(Closed(arrow), color, 1, true);   // smooths the filled shape's edges
    }

    /// <summary>
    /// A horizontal bar (a slider's track or a progress bar): a framed cut-corner channel with the filled part
    /// (<paramref name="fraction"/> of its width, 0–1) in orange.
    /// </summary>
    public static void DrawBar(CanvasItem c, Rect2 rect, float fraction, float scale, bool focused = false)
    {
        float cut = Math.Min(rect.Size.Y / 2, 6 * scale);
        c.DrawColoredPolygon(CutRect(rect, 0, 0, cut, cut), new Color(0, 0, 0, 0.6f));
        float inset = 3 * scale;
        var inner = rect.Grow(-inset);
        float width = inner.Size.X * Math.Clamp(fraction, 0, 1);
        if (width >= 1)
        {
            var fill = new Rect2(inner.Position, new Vector2(width, inner.Size.Y));
            c.DrawPolygon(new[] { fill.Position, new Vector2(fill.End.X, fill.Position.Y), fill.End, new Vector2(fill.Position.X, fill.End.Y) },
                new[] { TextFocused, focused ? TextFocused : Text, Text, new Color("c05000") });
        }
        c.DrawPolyline(Closed(CutRect(rect.Grow(-0.5f * Math.Max(1, scale)), 0, 0, cut, cut)), focused ? FrameLight : Frame, Math.Max(1, scale), true);
    }

    /// <summary>
    /// The frame tube along a cut-corner shape: the dark core, then a light edge on each side of it (window pixels; at
    /// least one pixel each).
    /// </summary>
    private static void DrawTube(CanvasItem c, Rect2 rect, float cutA, float cutB, float scale, Color edge)
    {
        float line = Math.Max(1, MathF.Round(Bevel * scale * 0.5f, MidpointRounding.AwayFromZero));
        float core = Math.Max(2, MathF.Round(Bevel * scale, MidpointRounding.AwayFromZero));
        c.DrawPolyline(Closed(Inset(rect, line + core / 2, cutA, cutB)), FrameDark, core, true);
        c.DrawPolyline(Closed(Inset(rect, line / 2, cutA, cutB)), edge, line, true);
        c.DrawPolyline(Closed(Inset(rect, line * 1.5f + core, cutA, cutB)), edge with { A = 0.85f }, line, true);
    }

    /// <summary>The shape <paramref name="d"/> pixels inside a cut-corner rectangle (a 45° cut moves in by d·(2 − √2)).</summary>
    private static Vector2[] Inset(Rect2 rect, float d, float cutA, float cutB)
    {
        float shrink = d * (2 - MathF.Sqrt(2));
        return CutRect(rect.Grow(-d), Math.Max(0, cutA - shrink), Math.Max(0, cutA - shrink), Math.Max(0, cutB - shrink), Math.Max(0, cutB - shrink));
    }

    /// <summary>
    /// The outline of <paramref name="rect"/> with 45° cuts at its corners (clockwise from the top-left; a zero cut
    /// keeps the square corner, without repeating a point, so the polygon always triangulates).
    /// </summary>
    public static Vector2[] CutRect(Rect2 rect, float topLeft, float bottomRight, float topRight = 0, float bottomLeft = 0)
    {
        float x0 = rect.Position.X, y0 = rect.Position.Y, x1 = rect.End.X, y1 = rect.End.Y;
        var points = new List<Vector2>(8);
        void Corner(Vector2 a, Vector2 b, float cut)
        {
            points.Add(a);
            if (cut > 0) points.Add(b);
        }
        Corner(new Vector2(x0, y0 + topLeft), new Vector2(x0 + topLeft, y0), topLeft);
        Corner(new Vector2(x1 - topRight, y0), new Vector2(x1, y0 + topRight), topRight);
        Corner(new Vector2(x1, y1 - bottomRight), new Vector2(x1 - bottomRight, y1), bottomRight);
        Corner(new Vector2(x0 + bottomLeft, y1), new Vector2(x0, y1 - bottomLeft), bottomLeft);
        return points.ToArray();
    }

    private static Vector2[] Closed(Vector2[] points)
    {
        var closed = new Vector2[points.Length + 1];
        points.CopyTo(closed, 0);
        closed[^1] = points[0];
        return closed;
    }

    /// <summary>
    /// PT Sans from <paramref name="path"/> (<c>res://</c>, read through Godot's FileAccess: the project folder or an
    /// exported .pck, whose export filter must include <c>fonts/*.ttf</c> and <c>fonts/OFL.txt</c>; the fonts' .import
    /// files say "keep", so the export ships the .ttf itself rather than an imported FontFile).
    /// </summary>
    private static Font LoadFont(string path, bool bold)
    {
        var font = new FontFile
        {
            Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.Light,
            SubpixelPositioning = TextServer.SubpixelPositioning.Disabled, GenerateMipmaps = false,
        };
        if (font.LoadDynamicFont(path) != Error.Ok)
        {
            GD.PushWarning($"ui skin: cannot read {path}; using the system UI font");
            return bold ? UiFonts.Bold : UiFonts.Default;
        }
        // Characters PT Sans lacks (the ⟦key⟧ marker of a missing string) come from the system fonts.
        font.Fallbacks = new Godot.Collections.Array<Font> { bold ? UiFonts.Bold : UiFonts.Default };
        return font;
    }
}

/// <summary>Where the HUD gets its fonts (<see cref="UiSkin.Hud"/>): original point <paramref name="size"/> at <paramref name="scale"/> screen pixels per original pixel.</summary>
public interface IHudFonts
{
    UiFont Get(int size, bool bold, float scale);
}

/// <summary>Today's HUD fonts: the original's Tahoma design, system or decoded bitmap (<see cref="UiFonts.At"/>), until the asset milestone.</summary>
public sealed class OriginalHudFonts : IHudFonts
{
    public UiFont Get(int size, bool bold, float scale) => UiFonts.At(size, bold, scale);
}
