using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Menus;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using TextParagraph = OniNextgen.Formats.Templates.TextParagraph;

namespace OniNextgen.Game;

/// <summary>One laid-out line of a text area: its runs (text, font, colour, x from the area's left) and its height.</summary>
public sealed record TextLine(IReadOnlyList<(string Text, UiFont Font, Color Colour, float X)> Runs, float Y, float Height, float Ascent);

/// <summary>
/// The original's page painting (docs/formats/hud.md §3.2) on a dialog's virtual 640 × 480 canvas: a text area's
/// item font is the base, the page's IGPG font fields and then each paragraph's IGSt fields override it only where their
/// flags say (family, style, shade, size: headings are coloured, not bigger); paragraphs are left-aligned top-down,
/// word-wrapped, each advancing by its own lines (an empty paragraph by one line); colour spans of R-TextMarkup tint
/// parts of a paragraph. Sizes are the original point sizes at the canvas scale (<see cref="UiSkin.Hud"/>).
/// </summary>
public static class OniTextLayout
{
    /// <summary>The text console's main text font when the data has no dialog (Tahoma 7 bold orange).</summary>
    public static readonly FontInfo DefaultFont = new("TSFFTahoma", 1, 0xFFFF7F00, 7,
        FontInfoFields.Family | FontInfoFields.Style | FontInfoFields.Shade | FontInfoFields.Size);

    /// <summary>The virtual canvas the dialogs are laid out on.</summary>
    public static readonly Vector2 Canvas = new(640, 480);

    /// <summary>The scale and top-left of the virtual canvas fitted into a window (uniform, centred).</summary>
    public static (float Scale, Vector2 Origin) Fit(Vector2 window)
    {
        float k = Mathf.Min(window.X / Canvas.X, window.Y / Canvas.Y);
        return (k, (window - Canvas * k) / 2);
    }

    /// <summary>Lays <paramref name="paragraphs"/> out <paramref name="width"/> screen pixels wide, from y = <paramref name="top"/>.</summary>
    public static List<TextLine> Layout(IReadOnlyList<TextParagraph> paragraphs, FontInfo area, FontInfo? page, float width, float scale,
        float top = 0)
    {
        var lines = new List<TextLine>();
        float y = top;
        var pageFont = area.Apply(page);
        foreach (var paragraph in paragraphs)
        {
            var info = pageFont.Apply(paragraph.Font);
            var font = UiSkin.Hud.Get(info.Size > 0 ? info.Size : 7, info.Style == 1, scale);
            var colour = info.Shade == 0 ? Colors.White : HudDials.Argb(info.Shade | (info.Shade >> 24 == 0 ? 0xFF000000 : 0));
            var wrapped = Wrap(TextMarkup.Parse(paragraph.Text), width, font, colour);
            if (wrapped.Count == 0) wrapped.Add(new List<(string, Color, float)>());
            foreach (var line in wrapped)
            {
                lines.Add(new TextLine(line.Select(r => (r.Text, font, r.Colour, r.X)).ToList(), y, font.Height, font.Ascent));
                y += font.Height;
            }
        }
        return lines;
    }

    /// <summary>The height <paramref name="lines"/> take below their first line's top.</summary>
    public static float Height(IReadOnlyList<TextLine> lines, float top = 0) => lines.Count == 0 ? 0 : lines[^1].Y + lines[^1].Height - top;

    /// <summary>Draws laid-out lines at <paramref name="origin"/>, skipping those outside [clipTop, clipBottom).</summary>
    public static void Draw(CanvasItem c, IReadOnlyList<TextLine> lines, Vector2 origin, float alpha, float clipTop = float.MinValue,
        float clipBottom = float.MaxValue, bool shadow = true)
    {
        foreach (var line in lines)
        {
            float top = origin.Y + line.Y;
            // Only whole lines: a line cut by the area's bottom would run into the button below it.
            if (top < clipTop - 0.5f || top + line.Height > clipBottom + 0.5f) continue;
            foreach (var (text, font, colour, x) in line.Runs)
            {
                var at = new Vector2(origin.X + x, top + line.Ascent);
                if (shadow) c.DrawString(font.Font, at + Vector2.One, text, HorizontalAlignment.Left, -1, font.Size, new Color(0, 0, 0, 0.7f * alpha));
                c.DrawString(font.Font, at, text, HorizontalAlignment.Left, -1, font.Size, colour with { A = colour.A * alpha });
            }
        }
    }

    /// <summary>Spans broken into lines of coloured runs no wider than <paramref name="width"/> (at spaces; a newline breaks).</summary>
    public static List<List<(string Text, Color Colour, float X)>> Wrap(IReadOnlyList<TextSpan> spans, float width, UiFont font, Color colour)
    {
        var lines = new List<List<(string, Color, float)>> { new() };
        float x = 0;
        foreach (var span in spans)
        {
            var runColour = span.Colour is null ? colour : HudLayer.ColourOf(span.Colour);
            var parts = span.Text.Replace("\r", "").Split('\n');
            for (int p = 0; p < parts.Length; p++)
            {
                if (p > 0)
                {
                    lines.Add(new List<(string, Color, float)>());
                    x = 0;
                }
                foreach (string word in Words(parts[p]))
                {
                    float w = font.Width(word);
                    bool blank = word.Trim().Length == 0;
                    if (x > 0 && x + w > width && !blank)
                    {
                        lines.Add(new List<(string, Color, float)>());
                        x = 0;
                    }
                    if (x == 0 && blank && lines[^1].Count > 0) continue;
                    lines[^1].Add((word, runColour, x));
                    x += w;
                }
            }
        }
        while (lines.Count > 0 && lines[^1].Count == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    private static IEnumerable<string> Words(string text)
    {
        int start = 0;
        for (int i = 0; i < text.Length; i++)
            if (text[i] == ' ')
            {
                if (i > start) yield return text[start..i];
                yield return " ";
                start = i + 1;
            }
        if (start < text.Length) yield return text[start..];
    }

    /// <summary>
    /// Draws a part's nine-slice of <paramref name="texture"/> over <paramref name="rect"/> (screen pixels), the borders
    /// scaled by <paramref name="scale"/> (texels × the canvas scale), the middle stretched.
    /// </summary>
    public static void DrawNineSlice(CanvasItem c, Texture2D texture, NineSlice part, Rect2 rect, float scale, Color modulate)
    {
        float l = part.Left * scale, t = part.Top * scale, r = part.Right * scale, b = part.Bottom * scale;
        // Never let the borders overlap in a small rectangle.
        float fx = Mathf.Min(1, rect.Size.X / Mathf.Max(1, l + r)), fy = Mathf.Min(1, rect.Size.Y / Mathf.Max(1, t + b));
        l *= fx; r *= fx; t *= fy; b *= fy;
        float[] dx = { rect.Position.X, rect.Position.X + l, rect.End.X - r, rect.End.X };
        float[] dy = { rect.Position.Y, rect.Position.Y + t, rect.End.Y - b, rect.End.Y };
        float[] sx = { part.X, part.X + part.Left, part.X + part.Width - part.Right, part.X + part.Width };
        float[] sy = { part.Y, part.Y + part.Top, part.Y + part.Height - part.Bottom, part.Y + part.Height };
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
        {
            var dst = new Rect2(dx[i], dy[j], dx[i + 1] - dx[i], dy[j + 1] - dy[j]);
            var src = new Rect2(sx[i], sy[j], sx[i + 1] - sx[i], sy[j + 1] - sy[j]);
            if (dst.Size.X <= 0 || dst.Size.Y <= 0 || src.Size.X <= 0 || src.Size.Y <= 0) continue;
            c.DrawTextureRectRegion(texture, dst, src, modulate);
        }
    }

    /// <summary>A dialog item's rectangle on the screen: the dialog centred on the canvas, the item inside it.</summary>
    public static Rect2 Place(DialogRect dialog, DialogRect item, float scale, Vector2 origin, bool centred = true)
    {
        var dialogAt = centred ? (Canvas - new Vector2(dialog.Width, dialog.Height)) / 2 : new Vector2(dialog.X, dialog.Y);
        return new Rect2(origin + (dialogAt + new Vector2(item.X, item.Y)) * scale, new Vector2(item.Width, item.Height) * scale);
    }
}
